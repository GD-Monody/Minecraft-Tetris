"""把谱面渲染出的 WAV 转成游戏用的 OGG。

曲子不是采样素材拼的，是用 D:\\music 那套「谱面合成引擎」写的：
文本简谱 -> numpy 合成 -> WAV。谱面源文件在 docs/music/ 下，改完重新跑一遍就行。

用法（Windows，需要带 numpy 的 Python 3.10）：
    1) 渲染：
       "C:/Users/lenovo/AppData/Local/Programs/Python/Python310/python.exe" \
           D:/music/engine/jianpu.py docs/music/substrata_17.jianpu --wav D:/music/output/substrata_17.wav
    2) 转码：
       py -3 tools/music_make_ogg.py

为什么不用 soundfile 直接写 OGG：libsndfile 的 Vorbis 编码在这个环境里跑一半就被中断，
文件只留下 4KB 的头。改成调 ffmpeg（imageio-ffmpeg 自带一份，不用另装）。
"""

import glob
import os
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DST = os.path.join(ROOT, "Assets", "Resources", "Music")

# WAV 源目录 -> 目标文件名。名字和 MusicPlayer 里的路径一一对应。
JOBS = [
    (r"D:/music/output/substrata_17.wav", "substrata_17.ogg"),
    (r"D:/music/output/substrata_18.wav", "substrata_18.ogg"),
    (r"D:/music/output/substrata_19.wav", "substrata_19.ogg"),
]


def ffmpeg_exe():
    try:
        import imageio_ffmpeg
        return imageio_ffmpeg.get_ffmpeg_exe()
    except Exception:
        pass

    for cand in glob.glob(os.path.expanduser(
            r"~\AppData\Local\Programs\Python\Python310\Lib\site-packages\imageio_ffmpeg\binaries\ffmpeg*.exe")):
        return cand
    return None


def main():
    ff = ffmpeg_exe()
    if not ff:
        sys.exit("找不到 ffmpeg：先 pip install imageio-ffmpeg")

    for src, name in JOBS:
        if not os.path.exists(src):
            print("跳过（没有源文件）:", src)
            continue
        out = os.path.join(DST, name)
        cmd = [ff, "-y", "-hide_banner", "-loglevel", "error",
               "-i", src, "-c:a", "libvorbis", "-q:a", "5", out]
        subprocess.run(cmd, check=True)
        print(name, round(os.path.getsize(out) / 1024 / 1024, 2), "MB")


if __name__ == "__main__":
    main()
