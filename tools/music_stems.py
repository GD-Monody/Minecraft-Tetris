"""把一份谱面拆成单声部谱面，方便每个声部用不同的音源渲染再混回来。

为什么需要：钢琴想用 Salamander（只有钢琴），弦乐想用 VSCO（只有管弦乐）。
一个 MIDI 只能喂一个 SFZ，所以要拆轨渲染、再叠加。

用法：
    py -3 tools/music_stems.py docs/music/substrata_17.jianpu out_dir

产物：out_dir/substrata_17_piano.txt ...（每个声部一份，头部参数照抄原谱）

注意：拆的是 jianpu 渲染出来的 .txt（底层谱面格式），不是 .jianpu 本身 ——
先把 .jianpu 转成 .txt 再拆。
"""

import os
import sys


def split_stems(text):
    """按 [voice ...] 段切分，返回 [(voice_name, 段文本)]。"""
    head = []
    blocks = []
    cur = None

    for line in text.splitlines():
        s = line.strip()
        if s.startswith('[') and s.endswith(']'):
            if cur is not None:
                blocks.append(cur)
            name = s[1:-1].split()[0]
            cur = [name, [line]]
            continue
        if cur is None:
            head.append(line)
        else:
            cur[1].append(line)

    if cur is not None:
        blocks.append(cur)

    header = "\n".join(head).rstrip() + "\n\n"
    return header, [(name, header + "\n".join(lines) + "\n") for name, lines in blocks]


def main():
    if len(sys.argv) < 3:
        sys.exit("用法: py -3 tools/music_stems.py 谱面.txt 输出目录")

    src, outdir = sys.argv[1], sys.argv[2]
    text = open(src, encoding="utf-8").read()
    header, stems = split_stems(text)

    os.makedirs(outdir, exist_ok=True)
    base = os.path.splitext(os.path.basename(src))[0]

    for i, (name, body) in enumerate(stems):
        # 同名声部可能出现多次（比如两个 piano 段），加序号避免覆盖
        path = os.path.join(outdir, f"{base}_{i}_{name}.txt")
        with open(path, "w", encoding="utf-8") as f:
            f.write(body)
        print(path)

    print(f"共 {len(stems)} 个声部")


if __name__ == "__main__":
    main()
