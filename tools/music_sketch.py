"""按「每首一个风格」生成核心谱（16 小节素材）。

之前八首用的是同一个模板（弦乐铺底 + 钢琴旋律 + 大提琴 + 钟琴），
换的只有调式、速度和旋律型，所以听起来像同一首的变奏。

现在把「配器」也当成一个维度：每首固定一套乐器 + 一种织体，
从音色上就分得开，同时都保持安静的基调：

    leaf_01  钢琴独白      Dm 70   钢琴旋律 + 大提琴长音（没有铺底）
    leaf_02  拨弦          Am 84   钢琴旋律 + 拨弦四分音符 + 弱中提琴
    leaf_03  中提琴四重奏  Cm 66   中提琴旋律 + 弦乐铺底 + 大提琴
    leaf_04  长笛与竖琴    Gm 78   长笛旋律 + 竖琴琶音 + 大提琴
    leaf_05  电钢与颤音    Fm 82   电钢琶音 + 颤音弦乐铺底 + 钟琴
    leaf_06  双簧管与钢琴  Bm 88   双簧管旋律 + 钢琴琶音 + 大提琴
    leaf_07  单簧管        Em 74   单簧管旋律 + 钢琴和弦 + 拨弦低音
    leaf_08  竖琴与弦乐    Dm 90   竖琴琶音 + 弦乐铺底 + 钟琴（无主旋律）

产物：D:/music/scores/core/leaf_01.jianpu ... leaf_08.jianpu
核心谱只有 16 小节，加引子 / 拉长由 tools/music_arrange.py 负责。
"""

import os

# 和弦用「绝对音级」写：1~7 是本八度，8 以上是升八度（8 = 高八度的 1）。
# 这样 VI 级和弦就是 (6, 8, 10)，不会被写成低八度的 1 和 3。
PROGRESSIONS = {
    "i-VI-III-VII": [(1, 3, 5), (6, 8, 10), (3, 5, 7), (5, 7, 9)],
    "i-VII-VI-V": [(1, 3, 5), (7, 9, 11), (6, 8, 10), (5, 7, 9)],
    "i-iv-VII-III": [(1, 3, 5), (4, 6, 8), (7, 9, 11), (3, 5, 7)],
    "i-III-VII-iv": [(1, 3, 5), (3, 5, 7), (7, 9, 11), (4, 6, 8)],
}

# 旋律动机：每个动机是四小节一轮，(相对和弦根音的音级偏移, 拍数)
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


def beats_str(beats):
    return str(int(beats)) if float(beats).is_integer() else str(beats)


def note(deg, beats):
    return degree_to_jianpu(deg) + ":" + beats_str(beats)


def chord_cell(notes, beats):
    return "(" + " ".join(degree_to_jianpu(n) for n in notes) + "):" + beats_str(beats)


# ---------------- 织体（每种返回 16 个小节的文本，不带小节线） ----------------

def pat_chords(prog, bars):
    return [chord_cell(prog[b % len(prog)], 4) for b in range(bars)]


def pat_bass_whole(prog, bars):
    return [note(prog[b % len(prog)][0] - 7, 4) for b in range(bars)]


def pat_bass_half(prog, bars):
    out = []
    for b in range(bars):
        r = prog[b % len(prog)][0] - 7
        out.append(note(r, 2) + " " + note(r, 2))
    return out


def pat_bass_pizz(prog, bars):
    """四分音符的根音 / 五音交替，拨弦用。"""
    out = []
    for b in range(bars):
        root = prog[b % len(prog)][0] - 7
        out.append(" ".join([note(root, 1), note(root + 4, 1),
                             note(root, 1), note(root + 4, 1)]))
    return out


def pat_arp8(prog, bars, oct_shift=7):
    """八分音符分解和弦：根-五-三-五，一小节八个音。"""
    out = []
    order = [0, 4, 2, 4, 0, 4, 2, 4]
    for b in range(bars):
        root = prog[b % len(prog)][0] + oct_shift
        out.append(" ".join(note(root + o, 0.5) for o in order))
    return out


def pat_melody(motif, prog, bars, oct_shift=0):
    out = []
    for b in range(bars):
        root = prog[b % len(prog)][0] + oct_shift
        out.append(" ".join(note(root + off, beat) for off, beat in motif[b % len(motif)]))
    return out


def pat_sparkle(prog, bars, oct_shift=7):
    out = []
    for b in range(bars):
        if b % 2 == 0:
            root = prog[b % len(prog)][0] + oct_shift
            out.append(note(root, 1) + " 0 0 0")
        else:
            out.append("0 0 0 0")
    return out


# ---------------- 风格表 ----------------
# parts 每项：(声部名, 织体, gain, pan, verb)
STYLES = [
    dict(name="leaf_01", key="Dm", bpm=70, prog="i-VI-III-VII", motif="arch",
         parts=[("piano", "melody", 0.52, 0.0, 0.42),
                ("cello", "bass_whole", 0.30, -0.14, 0.30)]),
    dict(name="leaf_02", key="Am", bpm=84, prog="i-VII-VI-V", motif="pulse",
         parts=[("piano", "melody", 0.50, 0.0, 0.40),
                ("pizz", "bass_pizz", 0.32, -0.18, 0.28),
                ("viola", "chords", 0.16, 0.16, 0.55)]),
    dict(name="leaf_03", key="Cm", bpm=66, prog="i-iv-VII-III", motif="sigh",
         parts=[("viola", "melody_low", 0.46, 0.06, 0.45),
                ("strings", "chords", 0.26, 0.0, 0.58),
                ("cello", "bass_half", 0.30, -0.16, 0.30)]),
    dict(name="leaf_04", key="Gm", bpm=78, prog="i-III-VII-iv", motif="arch",
         parts=[("flute", "melody", 0.46, 0.10, 0.40),
                ("harp", "arp8", 0.34, -0.12, 0.45),
                ("cello", "bass_whole", 0.26, -0.18, 0.28)]),
    dict(name="leaf_05", key="Fm", bpm=82, prog="i-VI-III-VII", motif="pulse",
         parts=[("epiano", "arp8", 0.40, 0.12, 0.45),
                ("trem", "chords", 0.22, -0.10, 0.55),
                ("bell", "sparkle", 0.14, 0.20, 0.60),
                ("bass", "bass_whole", 0.26, -0.16, 0.20)]),
    dict(name="leaf_06", key="Bm", bpm=88, prog="i-iv-VII-III", motif="sigh",
         parts=[("oboe", "melody", 0.44, 0.08, 0.40),
                ("piano", "arp8", 0.32, -0.10, 0.45),
                ("cello", "bass_half", 0.26, -0.18, 0.28)]),
    dict(name="leaf_07", key="Em", bpm=74, prog="i-VII-VI-V", motif="leap",
         parts=[("clarinet", "melody", 0.46, 0.06, 0.42),
                ("piano", "chords", 0.26, -0.08, 0.45),
                ("pizz", "bass_pizz", 0.26, -0.18, 0.26)]),
    dict(name="leaf_08", key="Dm", bpm=90, prog="i-III-VII-iv", motif="arch",
         parts=[("harp", "arp8", 0.36, 0.10, 0.45),
                ("strings", "chords", 0.26, 0.0, 0.55),
                ("cello", "bass_half", 0.26, -0.18, 0.28),
                ("bell", "sparkle", 0.12, 0.22, 0.62)]),
]

BARS = 16


def build(style):
    prog = PROGRESSIONS[style["prog"]]
    motif = MOTIFS[style["motif"]]

    lines = ["@key " + style["key"], "@meter 4/4", "@tempo " + str(style["bpm"]),
             "@reverb 0.42", ""]

    for voice, pattern, gain, pan, verb in style["parts"]:
        lines.append(f"[{voice} gain={gain} verb={verb} pan={pan}]")

        if pattern == "melody":
            bars = pat_melody(motif, prog, BARS)
        elif pattern == "melody_low":
            # 中提琴的音区比小提琴低，旋律整体下移一个八度，免得高音发紧
            bars = pat_melody(motif, prog, BARS, oct_shift=-7)
        elif pattern == "chords":
            bars = pat_chords(prog, BARS)
        elif pattern == "bass_whole":
            bars = pat_bass_whole(prog, BARS)
        elif pattern == "bass_half":
            bars = pat_bass_half(prog, BARS)
        elif pattern == "bass_pizz":
            bars = pat_bass_pizz(prog, BARS)
        elif pattern == "arp8":
            bars = pat_arp8(prog, BARS)
        elif pattern == "sparkle":
            bars = pat_sparkle(prog, BARS)
        else:
            raise ValueError("不认识的织体: " + pattern)

        for i in range(0, len(bars), 4):
            lines.append(" | ".join(bars[i:i + 4]) + " |")
        lines.append("")

    return "\n".join(lines)


def main():
    out_dir = "D:/music/scores/core"
    os.makedirs(out_dir, exist_ok=True)
    for st in STYLES:
        path = os.path.join(out_dir, st["name"] + ".jianpu")
        with open(path, "w", encoding="utf-8") as f:
            f.write(build(st))
        print(path, st["key"], st["bpm"], "+".join(p[0] for p in st["parts"]))


if __name__ == "__main__":
    main()
