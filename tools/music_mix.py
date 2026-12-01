"""分轨渲染 + 混音：每个声部配它最合适的音源，再叠加成一条成品。

为什么这么绕：Salamander 只有钢琴，VSCO 只有管弦乐，GM 什么都有但都不精。
一个 MIDI 只能喂一个 SFZ，所以拆轨 → 各用各的音源 → 求和。

声部 -> 音源 的对应写在 STEM_VOICES 里，按需改。

用法：
    py -3 tools/music_mix.py substrata_17
产物：D:/music/output/<曲名>_mix.wav（已归一化到 RMS -14.5）
"""

import os
import subprocess
import sys
import tempfile

import numpy as np
import soundfile as sf

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, "D:/music/engine")      # 复用引擎的 export_midi / score

D_MUSIC = "D:/music"
STEMS = os.path.join(D_MUSIC, "output")
SFIZZ = os.path.join(D_MUSIC, "tools", "sfizz", "bin", "Release", "sfizz_render.exe")
FLUIDSYNTH = os.path.join(D_MUSIC, "tools", "fluidsynth-v2.6.1-win10-x64-cpp11", "bin",
                          "fluidsynth.exe")
GM_SF2 = os.path.join(D_MUSIC, "tools", "sf2", "GeneralUser-GS.sf2")

SALAMANDER = os.path.join(D_MUSIC, "tools", "SalamanderGrandPiano-master",
                          "Salamander Grand Piano V3.sfz")
VSCO = os.path.join(D_MUSIC, "tools", "VSCO-2-CE-master", "Strings")
SFZ = {
    "victory": None,
    "violin": os.path.join(VSCO, "Violin Section", "violin_susvib.sfz"),
    "strings": os.path.join(VSCO, "Violin Section", "violin_susvib.sfz"),
    "cello": os.path.join(VSCO, "Cello Section", "cello_susvib.sfz"),
    "piano": SALAMANDER,
    # 这几个没有专门音源，走 GM
    "epiano": None, "bell": None, "bass": None, "pad": None, "organ": None,
    "pluck": None, "synth": None, "drums": None,
}

# 各轨的相对音量（混音时乘上去）。弦乐群通常要比钢琴低一档，否则糊成一团。
GAIN = {"piano": 1.0, "strings": 0.55, "violin": 0.6, "cello": 0.5,
        "bell": 0.5, "bass": 0.6, "epiano": 0.8, "pad": 0.6}

SR = 44100
TARGET_RMS_DB = -14.5


def render_sfz(sfz_path, mid, out_wav):
    cmd = [SFIZZ, "--sfz", sfz_path, "--midi", mid, "--wav", out_wav,
           "-s", str(SR), "--use-eot"]
    r = subprocess.run(cmd, capture_output=True, text=True)
    if r.returncode != 0:
        raise RuntimeError("sfizz 失败: " + (r.stderr or r.stdout)[-500:])
    return out_wav


def render_gm(mid, out_wav, gain=0.8, reverb=0.35):
    cmd = [FLUIDSYNTH, "-ni", "-F", out_wav, "-r", str(SR), "-g", str(gain),
           "-o", "synth.reverb.active=1",
           "-o", "synth.reverb.room-size=0.75",
           "-o", "synth.reverb.level=%.2f" % reverb,
           "-o", "synth.chorus.active=0",
           GM_SF2, mid]
    r = subprocess.run(cmd, capture_output=True, text=True)
    if r.returncode != 0:
        raise RuntimeError("fluidsynth 失败: " + (r.stderr or r.stdout)[-500:])
    return out_wav


def stem_midi(txt):
    """单声部谱面 -> MIDI（复用引擎的 export_midi）。"""
    import export_midi
    from score import Score
    out = tempfile.mktemp(suffix=".mid")
    with open(txt, encoding="utf-8") as f:
        score = Score(f.read())
    export_midi.export(score, out)
    return out


def main():
    if len(sys.argv) < 2:
        sys.exit("用法: py -3 tools/music_mix.py <曲名，如 substrata_17>")

    name = sys.argv[1]
    stems_dir = os.path.join(STEMS, f"stems_{name}")
    if not os.path.isdir(stems_dir):
        sys.exit(f"找不到拆好的声部：{stems_dir}（先跑 tools/music_stems.py）")

    files = sorted(f for f in os.listdir(stems_dir) if f.endswith(".txt"))
    if not files:
        sys.exit("声部目录是空的")

    mix = None
    used = []
    for f in files:
        voice = f.rsplit("_", 1)[-1].replace(".txt", "")     # substrata_17_2_piano.txt -> piano
        path = os.path.join(stems_dir, f)
        mid = stem_midi(path)

        tmp_wav = tempfile.mktemp(suffix=".wav")
        sfz = SFZ.get(voice)
        if sfz:
            render_sfz(sfz, mid, tmp_wav)
            src = "sfz:" + os.path.basename(sfz)
        else:
            render_gm(mid, tmp_wav)
            src = "gm"

        data, sr = sf.read(tmp_wav, dtype="float32", always_2d=True)
        if sr != SR:
            raise RuntimeError("采样率不一致: " + str(sr))

        mono = data.mean(axis=1)
        peak = float(np.abs(mono).max())
        if peak < 1e-4:
            print(f"  跳过 {voice}（渲染出来是静音）")
            continue

        # 各轨先按自身 RMS 拉到同一水平，再乘 GAIN：
        # 采样音源与 GM 之间的电平差能到 30dB，直接按固定增益混会把弱轨彻底淹没。
        # 每轨先拉到 -20dB RMS 这个“工作电平”，单轨不会削顶；最后一个整体归一化再补响度。
        rms_stem = float(np.sqrt((mono ** 2).mean()))
        data = data * (10 ** (-20.0 / 20.0) / max(rms_stem, 1e-9))

        g = GAIN.get(voice, 0.6)
        print(f"  {voice:<8} <- {src:<28} peak {peak:.3f}  rms {20*np.log10(max(rms_stem,1e-9)):.1f}dB  gain {g}")
        if mix is None:
            mix = data * g
        else:
            n = min(len(mix), len(data))
            mix = mix[:n] + data[:n] * g

        used.append(voice)

    if mix is None:
        sys.exit("所有声部都是静音，检查音源路径")

    # 首尾各做一个短淡入淡出：开头不能「啪」地一下就有声，结尾（尤其长音收尾）
    # 直接切断会留一个生硬的断口。曲线用升余弦，比线性听感自然。
    fade_in = int(1.2 * SR)
    fade_out = int(2.4 * SR)
    n = len(mix)
    fi = min(fade_in, n // 4)
    fo = min(fade_out, n // 4)
    if fi > 0:
        k = np.linspace(0.0, 1.0, fi, dtype="float32")
        mix[:fi] *= (0.5 - 0.5 * np.cos(np.pi * k))[:, None]
    if fo > 0:
        k = np.linspace(1.0, 0.0, fo, dtype="float32")
        mix[-fo:] *= (0.5 - 0.5 * np.cos(np.pi * k))[:, None]

    # 统一响度：按**峰值**归一，不按 RMS。
    # 钢琴这类瞬态大的音源，按 RMS 拉到 -14.5 会让峰值冲到 2.8 倍，只能再压回去，
    # 结果 RMS 反而只有 -25dB（第一版就是这样，听起来忽大忽小）。
    mono = mix.mean(axis=1)
    rms_before = float(np.sqrt((mono ** 2).mean()))
    peak = float(np.abs(mix).max())
    mix *= 0.94 / max(peak, 1e-9)
    rms_after = float(np.sqrt((mix.mean(axis=1) ** 2).mean()))
    print(f"归一化：峰值 {peak:.2f} -> 0.94，RMS {20*np.log10(max(rms_before,1e-9)):.1f} -> "
          f"{20*np.log10(max(rms_after,1e-9)):.1f} dB")

    out = os.path.join(STEMS, f"{name}_mix.wav")
    sf.write(out, mix, SR, subtype="PCM_16")
    print(f"混音完成：{out}　声部 {', '.join(used)}　时长 {len(mix)/SR:.1f}s")


if __name__ == "__main__":
    main()
