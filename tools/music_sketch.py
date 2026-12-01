"""批量生成「钢琴 + 弦乐」风格的 BGM 谱面。

手写八份谱太费时间，而且容易越写越像；这里把「配器 + 声部写法」固定成模板，
用不同的调式 / 速度 / 和声进行 / 旋律动机拼出不同的曲子。

每首的结构（16 小节）：
    strings  长音铺底（和声）
    piano    旋律（4 种动机之一，按和声落音）
    cello    低音（根音 + 五音）
    bell     稀疏点缀（第 9 小节起）

产物：D:/music/scores/core/leaf_01.jianpu ... leaf_08.jianpu（16 小节核心谱）

核心谱只是素材：加引子、拉长到 1:40~2:20 由 tools/music_arrange.py 负责。
两步分开，改旋律的时候只跑这一步，不会把排好的长度覆盖掉。
"""

import os

# 音级 -> 和声（根、三音、五音），简谱级数写法。大调/小调都按 @key 换算。
# 和弦用「绝对音级」写：1~7 是本八度，8 以上是升八度（8 = 高八度的 1）。
# 这样 VI 级和弦就是 (6, 8, 10)，不会被写成低八度的 1 和 3。
PROGRESSIONS = {
    "i-VI-III-VII": [(1, 3, 5), (6, 8, 10), (3, 5, 7), (5, 7, 9)],
    "i-VII-VI-V": [(1, 3, 5), (7, 9, 11), (6, 8, 10), (5, 7, 9)],
    "i-iv-VII-III": [(1, 3, 5), (4, 6, 8), (7, 9, 11), (3, 5, 7)],
    "i-III-VII-iv": [(1, 3, 5), (3, 5, 7), (7, 9, 11), (4, 6, 8)],
}

# 旋律动机：每个动机是「每小节 4 拍的音符序列」，用级数偏移表示相对和弦根音
MOTIFS = {
    "arch": [  # 上行再下行
        [(0, 1), (2, 1), (4, 1), (2, 1)],
        [(0, 2), (2, 2)],
        [(0, 1), (4, 1), (2, 2)],
        [(4, 4)],
    ],
    "sigh": [  # 叹息式下行
        [(4, 1), (2, 1), (0, 1), (-1, 1)],
        [(2, 2), (0, 2)],
        [(4, 2), (2, 2)],
        [(0, 4)],
    ],
    "pulse": [  # 重复音 + 跳进
        [(2, 0.5), (2, 0.5), (4, 1), (2, 2)],
        [(0, 1), (2, 1), (0, 2)],
        [(4, 0.5), (4, 0.5), (2, 1), (0, 2)],
        [(2, 4)],
    ],
    "leap": [  # 大跳
        [(0, 2), (4, 2)],
        [(2, 1), (4, 1), (2, 2)],
        [(4, 2), (7, 2)],
        [(4, 2), (2, 2)],
    ],
}

def degree_to_jianpu(deg):
    """音级 1~7 写成简谱；超过 7 升八度加 '，小于 1 降八度加 ,。

    注意音级从 1 开始（1 = 调主音），不是从 0 —— 第一版按 0 起算，
    整个和声进行都错位了一级（Dm 写成 (2 4 6) 了）。
    """
    d = (deg - 1) % 7 + 1
    octave = (deg - 1) // 7
    if octave > 0:
        return str(d) + "'" * octave
    if octave < 0:
        return str(d) + "," * (-octave)
    return str(d)


def chord_cell(notes, beats):
    return "(" + " ".join(degree_to_jianpu(n) for n in notes) + "):" + str(beats)


def build(key, bpm, progression_name, motif_name, title_comment):
    prog = PROGRESSIONS[progression_name]
    motif = MOTIFS[motif_name]

    lines = []
    lines.append("@key " + key)
    lines.append("@meter 4/4")
    lines.append("@tempo " + str(bpm))
    lines.append("@reverb 0.42")
    lines.append("")

    # strings：每小节一个长和弦
    lines.append("[strings gain=0.30 verb=0.58]")
    for bar in range(16):
        ch = prog[bar % len(prog)]
        lines.append(chord_cell(ch, 4) + " |")
    lines.append("")

    # cello：低八度根音，两拍一次（低音只给根音，加五音会和弦乐打架）
    lines.append("[cello gain=0.34 verb=0.30 pan=-0.14]")
    for bar in range(16):
        root = prog[bar % len(prog)][0]
        r = degree_to_jianpu(root - 7)
        lines.append(f"{r}:2 {r}:2 |")
    lines.append("")

    # piano：动机按小节循环，落音跟着和弦走
    lines.append("[piano gain=0.50 verb=0.42]")
    for bar in range(16):
        root = prog[bar % len(prog)][0]
        pattern = motif[bar % len(motif)]
        cells = []
        for offset, beats in pattern:
            cells.append(degree_to_jianpu(root + offset) + ":" + (str(int(beats)) if float(beats).is_integer() else str(beats)))
        lines.append(" ".join(cells) + " |")
    lines.append("")

    # bell：后八小节每两小节一个音
    lines.append("[bell gain=0.13 verb=0.6 pan=0.18]")
    for bar in range(16):
        if bar >= 8 and bar % 2 == 0:
            root = prog[bar % len(prog)][0]
            note = degree_to_jianpu(root + 7)
            lines.append(f"{note}:1 0 0 0 |")
        else:
            lines.append("0 0 0 0 |")

    return "\n".join(lines) + "\n"


PLANS = [
    ("Dm", 76, "i-VI-III-VII", "arch", "D 小调 / 76bpm / 拱形旋律 —— 偏安静"),
    ("Em", 88, "i-III-VII-iv", "sigh", "E 小调 / 88bpm / 叹息式下行"),
    ("Cm", 72, "i-VII-VI-V", "pulse", "C 小调 / 72bpm / 重复音推进，最沉的一首"),
    ("Gm", 92, "i-iv-VII-III", "leap", "G 小调 / 92bpm / 有跳进的旋律"),
    ("Am", 84, "i-VI-III-VII", "sigh", "A 小调 / 84bpm / 叹息式，和 17 同调不同速"),
    ("Fm", 80, "i-iv-VII-III", "arch", "F 小调 / 80bpm / 拱形旋律"),
    ("Bm", 96, "i-III-VII-iv", "pulse", "B 小调 / 96bpm / 稍快，推进感"),
    ("Cm", 68, "i-VII-VI-V", "leap", "C 小调 / 68bpm / 最慢的一首"),
]


def main():
    out_dir = "D:/music/scores/core"
    os.makedirs(out_dir, exist_ok=True)
    for i, (key, bpm, prog, motif, comment) in enumerate(PLANS, start=1):
        text = build(key, bpm, prog, motif, comment)
        path = os.path.join(out_dir, "leaf_%02d.jianpu" % i)
        with open(path, "w", encoding="utf-8") as f:
            f.write(text)
        print(path, key, bpm, motif)


if __name__ == "__main__":
    main()
