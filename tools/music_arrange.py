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

# 引子里怎么处理某个声部，按「它在这一首里干什么」判断，而不是只看乐器名 ——
# 中提琴在《中提琴四重奏》里是主旋律，在《拨弦》那首里只是铺底和弦。
# 判断依据是第一小节的内容：带和弦记号 = 铺底；起手就休止 = 主奏；
# 拨弦 / 竖琴 / 震音 = 连续的伴奏织体，引子里照原样走；其余按低音处理。
BASS_VOICES = {"cello", "bass", "pizz", "contrabass"}
MOTION_VOICES = {"harp", "trem"}
# 能持续发声的乐器（长音）与一碰就衰减的乐器（钢琴 / 拨弦 / 钟琴）要区别对待：
# 前者在引子里拉一个两小节的长和弦才稳，后者拉两小节只会响一下就没了。
SUSTAINED = {"strings", "pad", "violin", "viola", "trem", "cello", "bass",
             "flute", "oboe", "clarinet", "organ"}


def note_count(bar):
    n = 0
    for tok in bar.replace("(", " ").replace(")", " ").split():
        if tok in ("|", "0") or tok.startswith("0:"):
            continue
        n += 1
    return n


def role_of(name, bars):
    if "(" in bars[0]:
        return "pad"
    if name in BASS_VOICES:
        return "bass"
    if name in MOTION_VOICES or note_count(bars[0]) >= 6:
        return "motion"      # 分解和弦之类的连续织体，引子里照原样走会有生气
    return "lead"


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
        role = role_of(name, bars)
        core = trim_tail_rests(bars) if role == "lead" else list(bars)

        lines.append(head)

        # ---- 引子 ----
        # 铺底和弦**两小节一个**。为什么不做成一小节一个：弦乐音源每个音自带 0.4~1 秒
        # 渐强，一小节换一次就是每秒一次「涨-断」，也就是听感上的「一顿一顿」。
        # 两小节一个和弦，整段引子只换一次。
        if role == "lead":
            # 主奏在第 3 小节进一个长音（引子的「起句」），到第 5 小节才正式起旋律。
            # 一直休止到第 5 小节的话，前面四小节只剩铺底，音量会比正题低十几 dB，
            # 听起来像「没声了」而不是「在铺垫」。
            first = first_token(core[0])
            if first is None:
                lines.append(f"0:{half_beats * 2} |")
            else:
                lines.append(f"0:{half_beats} {retime(first, half_beats)} |")
        elif role == "bass" and name in SUSTAINED:
            a = first_token(bars[0])
            b = first_token(bars[min(len(bars) - 1, intro // 2)])
            if a is None or b is None:
                lines.append(f"0:{half_beats * 2} |")
            else:
                lines.append(f"{retime(a, half_beats)} {retime(b, half_beats)} |")
        elif role in ("bass", "motion"):
            # 拨弦低音 / 竖琴 / 分解和弦这类连续织体：引子里照原样走
            for i in range(0, min(intro, len(bars)), 4):
                lines.append(" | ".join(bars[i:i + 4]) + " |")
        elif role == "pad" and name not in SUSTAINED:
            # 钢琴和弦 / 电钢和弦：一小节一个，别硬拉长
            for i in range(0, min(intro, len(bars)), 4):
                lines.append(" | ".join(bars[i:i + 4]) + " |")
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
            new_bars.append(rest_bar() if (role == "lead" and is_rest(src)) else src)

        # ---- 尾奏 ----
        if role == "lead":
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
