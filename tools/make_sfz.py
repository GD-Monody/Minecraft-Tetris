"""给一堆采样 wav 生成 SFZ 映射（VSCO 2 CE 只发 wav，不带 SFZ）。

VSCO 的采样是稀疏的：小提琴合奏只有 A2 / B2 / D3 / F#3 / G2 / A3 / C4 / E4 / G4 / B4 / D5 这些点，
靠 SFZ 的 pitch_keycenter 让 sfizz 自动移调填补中间的音。所以这里按音高排序，
每个采样负责「到下一个采样的一半」那段键域。

文件名里的信息用正则抓：
    VlnEns_susVib_A2_v1.wav        -> 音名 A2，力度层 1
    susvib_A2_v1_1.wav             -> 音名 A2，力度层 1
    ..._F#3_v2.wav                 -> 音名 F#3

用法（当前两条实际在用的命令）：
    py -3 tools/make_sfz.py ".../Violin Section/susVib" ".../Violin Section/violin_susvib.sfz" --release 2.0
    py -3 tools/make_sfz.py ".../Cello Section/susVib"  ".../Cello Section/cello_susvib.sfz"   --release 1.0

release 给这么长是为了让上一个和弦拖进下一个和弦的起音里 —— 弦乐是每小节换和弦的长音，
掐在拍点上换就变成一下一下地「涨-断」。
"""

import os
import re
import sys

NOTE_BASE = {"C": 0, "D": 2, "E": 4, "F": 5, "G": 7, "A": 9, "B": 11}
# 音名 -> MIDI：C4 = 60（科学音高，A4 = 69）
NOTE_RE = re.compile(r"([A-G])([#b]?)(-?\d+)")


def parse_note(name):
    """从文件名里抓最后一个音名，返回 (midi, vel_layer)。"""
    stem = os.path.splitext(name)[0]
    matches = list(NOTE_RE.finditer(stem))
    if not matches:
        return None, None

    m = matches[-1]
    letter, accidental, octave = m.group(1), m.group(2), int(m.group(3))
    midi = NOTE_BASE[letter] + (1 if accidental == "#" else -1 if accidental == "b" else 0)
    midi += (octave + 1) * 12

    # 力度层：v1 / v2 / v3（有些文件还带 _1 后缀）
    vmatch = re.search(r"[_v](\d+)", stem[m.end():])
    layer = int(vmatch.group(1)) if vmatch else 1
    return midi, layer


def build(sample_dir, out_sfz, display_name, attack=0.01, release=1.2):
    files = sorted(f for f in os.listdir(sample_dir) if f.lower().endswith(".wav"))
    entries = []
    for f in files:
        midi, layer = parse_note(f)
        if midi is None:
            continue
        entries.append((midi, layer, os.path.join(sample_dir, f)))

    if not entries:
        sys.exit("这个目录里没认出任何音名，检查文件名格式")

    entries.sort(key=lambda e: (e[1], e[0]))

    # 每个音高只留**力度层最高**的那一版，不做 lovel/hivel 分层。
    # 分层本来也没什么用：混音时每个声部都会整体归一化，层间差别早被抹平了，
    # 力度靠 MIDI 的 velocity 走。
    by_pitch = {}
    for midi, layer, path in entries:
        if midi not in by_pitch or layer > by_pitch[midi][0]:
            by_pitch[midi] = (layer, path)

    pitches = sorted(by_pitch)
    lines = [
        "// 由 tools/make_sfz.py 生成，采样来自 VSCO 2 CE（CC0）",
        "// 注意：键域必须写 lokey/hikey，**不能**写 key=a-b —— sfizz 1.2.3 认不出后者，",
        "// 会把整个 region 静音（不报错，只渲染出静音，很难查）。力度交给 MIDI velocity。",
        "",
    ]

    for i, midi in enumerate(pitches):
        _layer, path = by_pitch[midi]
        prev_midi = pitches[i - 1] if i > 0 else midi - 2
        next_midi = pitches[i + 1] if i + 1 < len(pitches) else midi + 2
        lo = midi - (midi - prev_midi) // 2
        hi = midi + (next_midi - midi) // 2
        # 两端直接放开到 0 / 127：VSCO 的音域有限（小提琴合奏只到 D5），
        # 旋律跑到 D5 以上本来会整段没声。放开之后靠移调硬顶，高音会薄，
        # 但总比静音好；要更好听得把旋律写进音域内，那是编曲的事。
        if i == 0:
            lo = 0
        if i == len(pitches) - 1:
            hi = 127
        # 采样写绝对路径。相对路径看着干净，但 sfizz 是按进程工作目录解析的、
        # 不是按 sfz 所在目录 —— 从别处调用就整库读不到，还不报错，只渲染出静音。
        abs_path = os.path.abspath(path).replace("\\", "/")
        # 包络：长音采样在 note-off 时如果立刻掐断，每个和弦换气的地方都会留一个洞，
        # 听起来就是「一顿一顿」。给一个 1 秒级的 release，让上一和弦的尾巴拖进
        # 下一和弦的起音里，接缝就听不出来了。attack 只给一点点，别削掉弓头。
        lines.append(f"<region> sample={abs_path} lokey={lo} hikey={hi} pitch_keycenter={midi} "
                     f"ampeg_attack={attack} ampeg_release={release}")

    lines.append("")

    os.makedirs(os.path.dirname(os.path.abspath(out_sfz)), exist_ok=True)
    with open(out_sfz, "w", encoding="utf-8") as f:
        f.write("\n".join(lines))

    print(f"{os.path.basename(out_sfz)}: attack={attack}s release={release}s，"
          f"{len(pitches)} 个 region，音域 {pitches[0]}~{pitches[-1]}（MIDI）")


def main():
    if len(sys.argv) < 3:
        sys.exit("用法: py -3 tools/make_sfz.py <采样目录> <输出.sfz>")

    sample_dir, out_sfz = sys.argv[1], sys.argv[2]
    name = os.path.splitext(os.path.basename(out_sfz))[0]
    attack, release = 0.01, 1.2
    for i, a in enumerate(sys.argv):
        if a == "--attack" and i + 1 < len(sys.argv):
            attack = float(sys.argv[i + 1])
        elif a == "--release" and i + 1 < len(sys.argv):
            release = float(sys.argv[i + 1])
    build(sample_dir, out_sfz, name, attack, release)


if __name__ == "__main__":
    main()
