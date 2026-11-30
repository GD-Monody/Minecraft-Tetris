"""程序生成火苗动画条（替换掉原来从原版 jar 里抠的那张）。

为什么要自己画：Fire.png 一直是从 Minecraft 的 jar 里取的 fire_0/fire_1，
换皮这轮没动它，游戏里一着火就露出原版贴图。现在按 Substrata 的调子自己生成。

构图沿用原来的排布（材质和 UV 都按这个来，改了就得同步动 shader / mesh）：
    图片 32 宽 × 512 高，竖直 32 帧，每帧 16 像素高；
    左 16 列 = 第一层（细高的火舌），右 16 列 = 第二层（矮一点、更密），
    两层叠着放才有厚度。

画法：
    · 每根火舌是一个随相位摆动的列，高度由两个不同频率的正弦决定——
      频率取整数倍才能在 32 帧上首尾闭合，否则循环播放时会有一下「跳帧」；
    · 越往上越容易被噪声咬掉，火苗尖端才会一跳一跳地散开；
    · 颜色按高度分四档（亮黄芯 → 橙 → 暗红边），不做渐变，保持像素硬边。

用法：
    py -3 tools/build_fire_original.py
产物：
    Assets/Resources/Fire.png（覆盖，.meta 不动，GUID 和导入设置都保留）
    Logs/fire_preview.png     32 帧缩略图，检查用
"""

import math
import os

from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "Assets", "Resources", "Fire.png")
PREVIEW = os.path.join(ROOT, "Logs", "fire_preview.png")

TILE = 16          # 每层每帧 16x16
FRAMES = 32        # 32 帧

# 四档火色：底部的芯最亮，越靠上越暗（真实火焰是上暗下亮）
CORE = (255, 228, 142)
HOT = (250, 178, 78)
MID = (232, 126, 52)
EDGE = (196, 78, 40)


def noise(x, y, seed):
    """便宜的确定性噪声（和贴图生成器里用的是同一套整数散列）。"""
    n = (x * 374761393 + y * 668265263 + seed * 1442695041) & 0xFFFFFFFF
    n = (n ^ (n >> 13)) * 1274126177 & 0xFFFFFFFF
    return ((n ^ (n >> 16)) & 0xFFFF) / 65535.0


def build_layer(frame, layer):
    """画某一帧的某一层，返回 16x16 的 RGBA 像素表。"""
    ph = 2.0 * math.pi * frame / FRAMES
    pix = [[(0, 0, 0, 0)] * TILE for _ in range(TILE)]

    for x in range(TILE):
        # 整列随机空掉：火苗之间要有缝。不留缝的话 16px 下就是一堵橙色的墙，
        # 远处看根本不像火（第一版就是这个毛病）
        if noise(x, 3, 17 + frame * 5 + layer * 29) < 0.17:
            continue

        # 每列的火舌高度。两个频率都是整数倍，保证 32 帧首尾接得上
        wave = (math.sin(ph + x * 0.62) * 0.55
                + math.sin(2 * ph + x * 1.31) * 0.28
                + math.sin(3 * ph + x * 0.27) * 0.17)
        # 每列再乘一个固定的随机系数：光靠正弦会让所有列一起起伏，
        # 看着像一堵墙在呼吸；加了这个偏移，每根火舌的高低才是"各自为政"的
        tongue = 0.82 + 0.36 * noise(x, 0, 41 + layer * 97)
        if layer == 0:
            h = TILE * (0.74 + 0.30 * wave) * tongue     # 高、细，负责「窜」
        else:
            h = TILE * (0.50 + 0.28 * wave) * tongue     # 矮、密，负责「厚」

        # 边上两列不要顶到头，火舌才是尖的而不是一堵墙
        if x < 2 or x > TILE - 3:
            h *= 0.72

        for y in range(TILE):
            up = TILE - 1 - y                  # 0 = 底部
            if up > h:
                continue

            rel = up / max(h, 1.0)             # 0 底部 → 1 尖端
            # 越靠尖端越容易被噪声咬掉，做出跳动和离散的火星
            bite = noise(x, y, frame * 13 + layer * 71)
            # 连底部也留一点洞：火焰本体是半透的，不是一整块实心
            if bite < 0.20 + rel * rel * 0.92:
                continue
            # 顶部再随机掉一些格子，尖端就不会是齐平的一条
            if rel > 0.78 and bite < 0.55:
                continue

            if rel < 0.22:
                c = CORE
            elif rel < 0.5:
                c = HOT
            elif rel < 0.78:
                c = MID
            else:
                c = EDGE
            pix[y][x] = (c[0], c[1], c[2], 255)

    return pix


def main():
    atlas = Image.new("RGBA", (32, FRAMES * TILE), (0, 0, 0, 0))

    for f in range(FRAMES):
        for layer in range(2):
            pix = build_layer(f, layer)
            for y in range(TILE):
                for x in range(TILE):
                    atlas.putpixel((layer * TILE + x, f * TILE + y), pix[y][x])

    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    atlas.save(OUT)
    print("已生成", OUT, atlas.size)

    # 预览：32 帧按 8×4 拼一张，放大 4 倍
    scale = 4
    cols, rows = 8, 4
    gap = 4
    pw = cols * (32 * scale // 2 + gap) + gap
    ph_ = rows * (TILE * scale + gap) + gap
    sheet = Image.new("RGB", (pw, ph_), (24, 26, 32))
    for f in range(FRAMES):
        frame = atlas.crop((0, f * TILE, 32, (f + 1) * TILE)).resize(
            ((32 * scale) // 2, TILE * scale), Image.NEAREST)
        cx = gap + (f % cols) * (frame.width + gap)
        cy = gap + (f // cols) * (frame.height + gap)
        sheet.paste(frame, (cx, cy), frame)
    os.makedirs(os.path.dirname(PREVIEW), exist_ok=True)
    sheet.save(PREVIEW)
    print("预览", PREVIEW)


if __name__ == "__main__":
    main()
