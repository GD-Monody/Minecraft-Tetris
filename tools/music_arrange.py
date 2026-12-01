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


# 每首的引子用不同「起法」，否则十一首的开头会像同一个模板：
#   leadfirst  主奏独奏两小节，铺底和低音第 3 小节才进
#   motion     伴奏织体（分解和弦 / 拨弦 / 竖琴）先独自走两小节
#   drone      只有低音长音，别的都不进
#   pad        只有铺底和弦慢慢铺开，主奏第 5 小节才进
#   bell       钟琴先敲两下当信号，铺底垫在底下
#   pickuphalf 铺底 + 低音从头走，主奏第 3 小节先出一个长音
INTRO_PLAN = {
    "leaf_01": "drone",         # 05 钢琴独白：大提琴低音先亮，钢琴第 5 小节才开口
    "leaf_02": "motion",        # 06 钢琴+拨弦：拨弦先走
    "leaf_03": "pad",           # 07 中提琴四重奏：弦乐先慢慢铺开
    "leaf_04": "motion",        # 08 长笛+竖琴：竖琴先走
    "leaf_05": "pad",           # 09 电钢+颤音：颤音弦乐先铺
    "leaf_06": "leadfirst",     # 10 双簧管：双簧管先自己吹两句
    "leaf_07": "pickuphalf",    # 11 单簧管：拨弦从头走，单簧管第 3 小节先出一个长音
    "leaf_08": "bell",          # 12 竖琴+弦乐：钟琴先敲两下
    "substrata_17": "pickuphalf",   # 13 钢琴+弦乐
    "substrata_18": "pad",          # 14 电钢分解：GM pad 先铺
    "substrata_19": "leadfirst",    # 15 弦乐+小提琴：小提琴先独奏
}


def intro_lines(role, name, bars, core, plan, half):
    """按方案生成引子（4 小节 = half*2 拍），返回若干行。"""
    total = half * 2
    n = len(bars)
    a = first_token(bars[0])
    b = first_token(bars[min(n - 1, 2)])
    sustain = name in SUSTAINED
    h1 = bars[0:2] if n >= 2 else bars
    h2 = bars[2:4] if n >= 4 else bars[-2:]

    rest_all = f"0:{total} |"
    rest_half = f"0:{half} |"

    def held(tok):
        return f"{retime(tok, half)} |" if tok else f"0:{half} |"

    def run(bs):
        return " | ".join(bs) + " |"

    if role == "lead":
        if plan == "leadfirst":
            return [run(core[:2]), "0 0 0 0 | 0 0 0 0 |"]
        if plan == "bell" and name == "bell":
            t1 = first_token(core[0])
            t2 = first_token(core[min(len(core) - 1, 2)])
            l1 = f"{retime(t1, 1)} 0 0 0 |" if t1 else "0 0 0 0 |"
            l2 = f"{retime(t2, 1)} 0 0 0 |" if t2 else "0 0 0 0 |"
            return [l1, l2]
        if plan == "pickuphalf":
            t = first_token(core[0])
            return [f"0:{half} {retime(t, half)} |" if t else rest_half]
        return [rest_all]

    if role == "pad":
        if plan == "drone":
            return [rest_all]
        if plan in ("leadfirst", "motion"):
            return [rest_half, held(b) if sustain else run(h2)]
        if sustain:
            return [f"{retime(a, half)} {retime(b, half)} |"] if a and b else [rest_all]
        return [run(h1), run(h2)]

    if role == "bass":
        if plan == "drone":
            return [f"{retime(a, half)} {retime(b, half)} |"] if (sustain and a and b) else [run(h1), run(h2)]
        if sustain:
            return [rest_half, held(b)] if plan in ("leadfirst", "motion", "pad", "bell") \
                else [f"{retime(a, half)} {retime(b, half)} |"]
        return [rest_half, run(h2)] if plan in ("leadfirst",) else [run(h1), run(h2)]

    if role == "motion":
        if plan == "drone":
            return [rest_all]
        if plan in ("leadfirst", "motion"):
            return [run(h1), run(h2)]
        return [rest_half, run(h2)]

    return [rest_all]


def arrange(text, intro=4, reps=2, outro=4, plan="pickuphalf"):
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
        # 每首用不同的起法（见 INTRO_PLAN），铺底和弦统一两小节一个 ——
        # 弦乐音源每个音自带 0.4~1 秒渐强，一小节换一次就是每秒一次「涨-断」。
        for line in intro_lines(role, name, bars, core, plan, half_beats):
            lines.append(line)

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

    # 引子方案按**输出文件名**查表（输出才是最终曲名，源文件是核心谱的名字）
    key = os.path.splitext(os.path.basename(dst))[0]
    plan = INTRO_PLAN.get(key, "pickuphalf")

    text = open(src, encoding="utf-8").read()
    result = arrange(text, intro, reps, outro, plan)
    os.makedirs(os.path.dirname(os.path.abspath(dst)), exist_ok=True)
    with open(dst, "w", encoding="utf-8") as f:
        f.write(result)
    print(dst, "->", intro + 16 * reps + outro, "小节，引子方案", plan)


if __name__ == "__main__":
    main()
