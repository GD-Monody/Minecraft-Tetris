"""一条命令出一首成品：谱面 -> 混音 -> 归一 -> OGG。

串起整条链路（每个环节的细节都在各自的脚本里）：
    jianpu -> txt -> 拆声部 -> 每轨渲染（钢琴 Salamander / 弦乐 VSCO / 其余 GM）
    -> 混音 -> 峰值归一 -> loudnorm -> OGG

用法：
    py -3 tools/music_batch.py leaf_01 leaf_02 ...
    py -3 tools/music_batch.py --as substrata_05 leaf_01     # 输出改名为 substrata_05

产物：D:/music/output/<名字>_mix.wav 与 Assets/Resources/Music/<名字>.ogg
"""

import os
import subprocess
import sys

PROJ = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
PY = r"C:/Users/lenovo/AppData/Local/Programs/Python/Python310/python.exe"
ENGINE = "D:/music/engine"
SCORES = "D:/music/scores"
OUTPUT = "D:/music/output"
MUSIC_DST = os.path.join(PROJ, "Assets", "Resources", "Music")

FFMPEG = r"C:/Users/lenovo/AppData/Local/Programs/Python/Python310/lib/site-packages/imageio_ffmpeg/binaries/ffmpeg-win-x86_64-v9.0.2.exe"


def run(cmd, desc):
    r = subprocess.run(cmd, capture_output=True, text=True)
    if r.returncode != 0:
        print("  ✗", desc)
        print((r.stderr or r.stdout)[-600:])
        return False
    return True


def build(name, out_name=None):
    out_name = out_name or name
    src = os.path.join(SCORES, name + ".jianpu")
    txt = os.path.join(SCORES, name + ".txt")
    stems = os.path.join(OUTPUT, "stems_" + name)

    if not os.path.exists(src):
        print("  ✗ 没有谱面:", src)
        return False

    print("→", name)
    if not run([PY, os.path.join(ENGINE, "jianpu.py"), src, txt], "jianpu 转换"):
        return False
    if not run([PY, os.path.join(PROJ, "tools", "music_stems.py"), txt, stems], "拆声部"):
        return False
    if not run([PY, os.path.join(PROJ, "tools", "music_mix.py"), name], "混音"):
        return False

    mix = os.path.join(OUTPUT, name + "_mix.wav")
    if not os.path.exists(mix):
        return False

    ogg = os.path.join(MUSIC_DST, out_name + ".ogg")
    ok = run([FFMPEG, "-y", "-hide_banner", "-loglevel", "error",
              "-i", mix, "-af", "loudnorm=I=-16:TP=-1.5:LRA=11",
              "-c:a", "libvorbis", "-q:a", "6", ogg], "loudnorm + ogg")
    if ok:
        print("   完成", os.path.basename(ogg),
              round(os.path.getsize(ogg) / 1024 / 1024, 2), "MB")
    return ok


def main():
    args = sys.argv[1:]
    rename_map = {}
    pairs = []
    i = 0
    while i < len(args):
        if args[i] == "--as" and i + 2 < len(args):
            rename_map[args[i + 2]] = args[i + 1]     # source -> 输出名
            pairs.append(args[i + 2])
            i += 3
        else:
            pairs.append(args[i])
            i += 1

    for name in pairs:
        build(name, rename_map.get(name))


if __name__ == "__main__":
    main()
