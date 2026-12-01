"""把一段 16 小节的「核心谱面」排成一首完整长度的曲子。

问题：核心谱（music_sketch 生成的、以及手写的 substrata_17/18/19）都只有 16 小节，
一上来钢琴就弹，放 40 秒就没了。背景音乐这么短，听两轮就开始腻。

这个脚本干三件事，不动音符本身：
  1. 前面加 4 小节**引子**：钢琴 / 电钢 / 小提琴这些主奏声部全部休止，
     只有铺底（strings / pad）和低音在走 —— 低音还在引子后两小节才进来，
     有个「渐渐铺开」的过程，不是一上来就满编制。
  2. 中间把 16 小节核心重复 reps 遍。
  3. 后面加 4 小节尾奏（复制核心的最后 4 小节，主奏声部在里面自然收束）。

4 + 16×2 + 4 = 40 小节。按 68~96bpm 算下来是 1:40 ~ 2:21，正好落在
「1 分半到 2 分半」这个区间里，不用按速度逐个调长度。

用法：
    py -3 tools/music_arrange.py 核心.jianpu 输出.jianpu [--intro 4] [--reps 2] [--outro 4]
"""

import os
import sys

# 主奏声部：引子里让它们歇着，把「开口」留给后面的正式段落
MELODIC = {"piano", "epiano", "violin", "bell", "pluck", "synth", "organ", "flute"}


def parse(text):
    """拆成 (头部参数行, [(声部头, [小节字符串...]), ...])"""
    header = []
    blocks = []
    cur = None

    for raw in text.splitlines():
        s = raw.strip()
        if not s:
            continue
        if s.startswith("@"):
            header.append(s)
            continue
        if s.startswith("["):
            cur = [s, []]
            blocks.append(cur)
            continue
        if cur is None:
            continue
        cur[1].append(s)

    out = []
    for head, body in blocks:
        joined = " ".join(body)
        bars = [b.strip() for b in joined.split("|")]
        bars = [b for b in bars if b]
        out.append((head, bars))
    return header, out


def rest_bar(beats=4):
    return " ".join(["0"] * beats)


def is_rest(bar):
    return all(tok in ("0", "r", "0.0") for tok in bar.split())


def trim_tail_rests(bars):
    """去掉主奏声部结尾的空小节。

    核心谱里主奏常常只弹前八小节、后面八小节留白（用来收尾）。直接循环整段的话，
    钢琴会「弹 8 小节、歇 24 小节」，整首变成铺底独奏。去掉结尾的留白再循环，
    钢琴才会均匀地贯穿全曲；收束句另外放在尾奏里。
    """
    end = len(bars)
    while end > 1 and is_rest(bars[end - 1]):
        end -= 1
    return bars[:end]


def first_token(bar):
    """取一小节里的第一个记号（和弦或单音），丢掉休止和多余音符。

    和弦是 "(1 3 5):4" 这种带空格的写法，不能直接 split，否则会切成 "(1" / "3" / "5):4"。
    """
    s = bar.strip()
    if s.startswith("("):
        end = s.find(")")
        if end < 0:
            return None
        tok = s[:end + 1]
        rest = s[end + 1:]
        if rest.startswith(":"):
            tok += ":" + rest[1:].split()[0]
        return tok
    for tok in s.split():
        if tok == "|" or tok == "0" or tok.startswith("0:"):
            continue
        return tok
    return None


def retime(tok, beats):
    """把记号改成指定拍数：'(1 3 5):4' -> '(1 3 5):8'，'1,:2' -> '1,:8'。"""
    base = tok.split(":")[0] if ":" in tok else tok
    return f"{base}:{beats}"


def arrange(text, intro=4, reps=2, outro=4):
    header, blocks = parse(text)
    lines = list(header)
    lines.append("")

    body_len = 16 * reps
    half_beats = max(1, intro // 2) * 4        # 引子里「一个和弦」占几拍

    for head, bars in blocks:
        name = head[1:].split()[0]
        melodic = name in MELODIC
        core = trim_tail_rests(bars) if melodic else list(bars)

        lines.append(head)

        # ---- 引子 ----
        # 铺底和弦**两小节一个**，主奏全休止，低音在后半段进来。
        # 为什么不做成一小节一个和弦：弦乐音源每个音有自己的渐强，
        # 一小节换一次就是每秒一次「涨-断」，也就是听感上的「一顿一顿」。
        # 两小节一个和弦，整段引子只有一次换和弦。
        if melodic:
            lines.append(f"0:{half_beats * 2} |")
        elif name in ("cello", "bass"):
            root = first_token(bars[min(len(bars) - 1, intro // 2)])
            if root is None:
                lines.append(f"0:{half_beats * 2} |")
            else:
                lines.append(f"0:{half_beats} {retime(root, half_beats)} |")
        else:
            a = first_token(bars[0])
            b = first_token(bars[min(len(bars) - 1, intro // 2)])
            if a is None or b is None:
                lines.append(f"0:{half_beats * 2} |")
            else:
                lines.append(f"{retime(a, half_beats)} {retime(b, half_beats)} |")

        # ---- 正文 ----
        new_bars = []
        for i in range(body_len):
            src = core[i % len(core)]
            new_bars.append(rest_bar() if (melodic and is_rest(src)) else src)

        # ---- 尾奏 ----
        if melodic:
            new_bars.append(core[-1])
            new_bars.extend([rest_bar()] * max(0, outro - 1))
        else:
            new_bars.extend(bars[-outro:])

        for i in range(0, len(new_bars), 4):
            chunk = new_bars[i:i + 4]
            lines.append(" | ".join(chunk) + " |")
        lines.append("")

    return "\n".join(lines)


def main():
    args = [a for a in sys.argv[1:]]
    if len(args) < 2:
        sys.exit("用法: py -3 tools/music_arrange.py 核心.jianpu 输出.jianpu "
                 "[--intro 4] [--reps 2] [--outro 4]")

    src, dst = args[0], args[1]
    intro, reps, outro = 4, 2, 4
    for i, a in enumerate(args):
        if a == "--intro" and i + 1 < len(args):
            intro = int(args[i + 1])
        elif a == "--reps" and i + 1 < len(args):
            reps = int(args[i + 1])
        elif a == "--outro" and i + 1 < len(args):
            outro = int(args[i + 1])

    text = open(src, encoding="utf-8").read()
    result = arrange(text, intro, reps, outro)
    os.makedirs(os.path.dirname(os.path.abspath(dst)), exist_ok=True)
    with open(dst, "w", encoding="utf-8") as f:
        f.write(result)
    print(dst, "->", intro + 16 * reps + outro, "小节")


if __name__ == "__main__":
    main()
