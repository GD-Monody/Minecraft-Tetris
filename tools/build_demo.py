"""把一遍过的游戏录屏剪成课程 Demo：片头卡 + 分段裁切 + 字幕条 + 片尾卡。

用法：py -3 tools/build_demo.py
输入：交付材料/2026-12-12 15-34-19.mkv（OBS 一次录完的素材）
输出：交付材料/07_Demo视频/demo.mp4
中间文件在 Logs/demo_build/，每段单独编码，改哪段只重跑哪段。
"""

import os
import subprocess

import imageio_ffmpeg
from PIL import Image, ImageDraw, ImageFont

ROOT = r"D:\DeepSeek-Harness\MinecraftTetris"
SRC = os.path.join(ROOT, "交付材料", "2026-12-12 15-34-19.mkv")
PHONE_SRC = r"C://Users//lenovo//Documents//xwechat_files//wxid_kdwmdnpwgvli22_93ae//msg//video//2026-12//13242b2b276caa2355699c9c28367f27.mp4"
OUT_DIR = os.path.join(ROOT, "交付材料", "07_Demo视频")
TMP = os.path.join(ROOT, "Logs", "demo_build")
FFMPEG = imageio_ffmpeg.get_ffmpeg_exe()

W, H, FPS = 1920, 1080, 30
FONT = "C\\:/Windows/Fonts/msyh.ttc"
FONT_BOLD = "C\\:/Windows/Fonts/msyhbd.ttc"
FONT_CARD = r"C:\Windows\Fonts\msyhbd.ttc"
FONT_CARD_R = r"C:\Windows\Fonts\msyh.ttc"

BG = (232, 237, 245)

# (名字, 源起始秒, 时长, 字幕)
SEGMENTS = [
    ("00_menu",     0.3,  3.2, "层落——把下落式方块玩法搬进三维场地"),
    ("01_play",     3.5, 14.0, "方块从上方落下，左右移动、旋转，整排填满就消掉"),
    ("02_workshop", 22.0, 26.5, "创意工坊：在 5×5×5 的建造盒里自己拼方块，最多 8 格"),
    ("03_size",     67.0,  5.5, "场地尺寸可调：长、宽、深都能改，这次把深度调到 5 层"),
    ("04_layer",    74.5, 21.5, "按 W / S 把方块往深处挪；右侧层俯视图标注每层还差几格"),
    ("05_rot",      96.0, 16.0, "方块能绕三个轴翻转：面内转、俯视转、前后翻，共 24 种朝向"),
    ("07_play2",   150.0, 36.0, "左上角记分数、消除行数与最高分，左下预览下一个方块"),
    ("08_rules",   216.0, 10.0, "规则页逐条列出玩法与特殊机制，机制可以单独关闭"),
]


def run(args):
    r = subprocess.run(args, capture_output=True, text=True)
    if r.returncode != 0:
        print("失败:", " ".join(args[:8]))
        print(r.stderr[-1200:])
        return False
    return True


def make_card(name, title, subtitle, lines):
    im = Image.new("RGB", (W, H), BG)
    d = ImageDraw.Draw(im)
    f_title = ImageFont.truetype(FONT_CARD, 180)
    f_sub = ImageFont.truetype(FONT_CARD_R, 54)
    f_line = ImageFont.truetype(FONT_CARD_R, 34)

    def center(text, font, y, fill):
        w = d.textbbox((0, 0), text, font=font)[2]
        d.text(((W - w) / 2, y), text, font=font, fill=fill)

    center(title, f_title, 330, (26, 34, 48))
    center(subtitle, f_sub, 560, (74, 85, 104))
    # 标题与副标题之间一条细线
    d.line([(W / 2 - 90, 530), (W / 2 + 90, 530)], fill=(150, 162, 180), width=2)
    for i, line in enumerate(lines):
        center(line, f_line, 760 + i * 56, (110, 120, 136))
    path = os.path.join(TMP, name + ".png")
    im.save(path)
    return path


def build_card_segment(name, card, dur):
    out = os.path.join(TMP, f"seg_{name}.mp4")
    args = [FFMPEG, "-y", "-hide_banner", "-loglevel", "error",
            "-loop", "1", "-t", str(dur), "-i", card,
            "-f", "lavfi", "-t", str(dur), "-i", "anullsrc=r=48000:cl=stereo",
            "-vf", f"fps={FPS},scale={W}:{H},setsar=1,format=yuv420p",
            "-c:v", "libx264", "-preset", "medium", "-crf", "20",
            "-c:a", "aac", "-b:a", "128k", "-ar", "48000", "-shortest", out]
    return run(args), out


def build_segment(name, start, dur, caption):
    out = os.path.join(TMP, f"seg_{name}.mp4")
    vf = [f"fps={FPS}", f"scale={W}:{H}", "setsar=1"]
    if caption:
        # 整幅宽的半透明字幕带 + 白字：字幕长短不一也不会溢出，浅色画面上也看得清
        vf.append("drawbox=x=0:y=930:w=iw:h=94:color=black@0.55:t=fill")
        alpha = f"min(1,max(0,(t-0.7)/0.4))*min(1,max(0,({dur - 0.9:.1f}-t)/0.5))"
        vf.append(
            "drawtext=fontfile='{}':text='{}':fontsize=44:fontcolor=white:"
            "x=(w-text_w)/2:y=952:alpha='{}'".format(FONT, caption, alpha)
        )
    vf.append("format=yuv420p")
    args = [FFMPEG, "-y", "-hide_banner", "-loglevel", "error",
            "-ss", str(start), "-t", str(dur), "-i", SRC,
            "-vf", ",".join(vf),
            "-af", "aresample=48000",
            "-c:v", "libx264", "-preset", "medium", "-crf", "20",
            "-c:a", "aac", "-b:a", "160k", "-ar", "48000", "-movflags", "+faststart", out]
    return run(args), out


def build_phone_segment(name, start, dur, caption):
    """竖屏录屏：缩到 860 高、贴顶留出字幕带，两边用游戏底色补满 1920 宽。"""
    out = os.path.join(TMP, f"seg_{name}.mp4")
    vf = [f"fps={FPS}", "scale=-2:860", "pad=1920:1080:(ow-iw)/2:30:color=0xE8EDF5", "setsar=1"]
    vf.append("drawbox=x=0:y=930:w=iw:h=94:color=black@0.55:t=fill")
    alpha = f"min(1,max(0,(t-0.7)/0.4))*min(1,max(0,({dur - 0.9:.1f}-t)/0.5))"
    vf.append("drawtext=fontfile='{}':text='{}':fontsize=44:fontcolor=white:"
              "x=(w-text_w)/2:y=952:alpha='{}'".format(FONT, caption, alpha))
    vf.append("format=yuv420p")
    args = [FFMPEG, "-y", "-hide_banner", "-loglevel", "error",
            "-ss", str(start), "-t", str(dur), "-i", PHONE_SRC,
            "-vf", ",".join(vf),
            # 手机录的是单声道，统一成 48k 立体声，否则和前后段拼不上
            "-af", "aresample=48000,aformat=channel_layouts=stereo",
            "-c:v", "libx264", "-preset", "medium", "-crf", "20",
            "-c:a", "aac", "-b:a", "160k", "-ar", "48000", "-movflags", "+faststart", out]
    return run(args), out


def main():
    os.makedirs(TMP, exist_ok=True)
    os.makedirs(OUT_DIR, exist_ok=True)

    card_in = make_card("card_intro", "层落", "三维体素下落解谜",
                        ["SUBSTRATA", "202511040287  鲍文凯   计算机 25-6"])
    card_out = make_card("card_outro", "层落", "一层层往下挖的方块解谜",
                         ["课程：虚拟现实导论　指导教师：刘宇涵",
                          "202511040287  鲍文凯   计算机 25-6"])

    parts = []
    ok, part = build_card_segment("intro", card_in, 3.0)
    if not ok:
        raise SystemExit(1)
    parts.append(part)

    for name, start, dur, cap in SEGMENTS:
        ok, part = build_segment(name, start, dur, cap)
        print(("  OK   " if ok else "  失败 ") + name)
        if not ok:
            raise SystemExit(1)
        parts.append(part)

    # 手机竖屏一段：插在规则页之后、收尾之前（对应分镜里的「手机竖屏」）
    ok, part = build_phone_segment("10_phone", 25.5, 10.5,
                                   "手机竖屏：左下拖动移动、右侧按键旋转落下；右边层俯视图逐层看")
    print(("  OK   " if ok else "  失败 ") + "10_phone")
    if not ok:
        raise SystemExit(1)
    parts.append(part)

    # 收尾：回到主菜单再淡出（放在手机段之后，别让视频在那儿断掉）
    ok, part = build_segment("09_end", 228.0, 3.5, None)
    print(("  OK   " if ok else "  失败 ") + "09_end")
    if not ok:
        raise SystemExit(1)
    parts.append(part)

    ok, part = build_card_segment("outro", card_out, 3.0)
    if not ok:
        raise SystemExit(1)
    parts.append(part)

    lst = os.path.join(TMP, "concat.txt")
    with open(lst, "w", encoding="utf-8") as f:
        for p in parts:
            f.write("file '{}'\n".format(p.replace(os.sep, "/")))

    silent = os.path.join(TMP, "joined.mp4")
    if not run([FFMPEG, "-y", "-hide_banner", "-loglevel", "error",
                "-f", "concat", "-safe", "0", "-i", lst, "-c", "copy", silent]):
        raise SystemExit(1)

    total = 3.0 + sum(s[2] for s in SEGMENTS) + 10.5 + 3.5 + 3.0
    final = os.path.join(OUT_DIR, "demo.mp4")
    ok = run([FFMPEG, "-y", "-hide_banner", "-loglevel", "error", "-i", silent,
              "-af", "afade=t=in:st=0:d=1.0,afade=t=out:st={:.2f}:d=1.5".format(total - 1.5),
              "-c:v", "copy", "-c:a", "aac", "-b:a", "160k", "-ar", "48000",
              "-movflags", "+faststart", final])
    if not ok:
        raise SystemExit(1)
    print("成片:", final, "{:.1f} MB".format(os.path.getsize(final) / 1048576))
    print("总时长 {:.1f}s".format(total))


if __name__ == "__main__":
    main()
