#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Build the 32px Substrata atlas, runtime copy, catalog and previews."""
import numpy as np
if __package__:
    from .substrata_materials import finish
else:
    from substrata_materials import finish

import colorsys
import json
import math
import os
import random
from PIL import Image

T = 16  # stamp grid
SIZE = 32
PAD = 1
COLS = 18

# ── 调色板（5 档：0 最亮 → 4 最暗；暗部偏冷、亮部偏暖）──────────────────
STONE = [(152, 152, 160), (136, 136, 146), (120, 120, 132), (102, 104, 118), (86, 88, 104),
         # 第 6 档只给侦测器镜片用，比暗部再深一截
         (58, 60, 74)]
DIRT = [(172, 126, 82), (152, 106, 66), (130, 88, 54), (108, 70, 44), (86, 54, 38)]
GRASS = [(122, 178, 80), (104, 158, 68), (86, 136, 56), (68, 114, 46), (52, 94, 38)]
SAND = [(240, 224, 178), (226, 208, 158), (210, 190, 138), (192, 170, 118), (174, 150, 100)]
GRAVEL = [(148, 144, 138), (130, 126, 122), (112, 108, 106), (94, 92, 92), (78, 76, 78)]
LOG = [(132, 98, 60), (116, 84, 50), (100, 70, 42), (84, 58, 36), (70, 48, 30)]
WATER = [(66, 118, 196), (54, 100, 178), (44, 84, 158), (36, 70, 136), (28, 56, 112)]
LAVA = [(240, 140, 52), (226, 108, 44), (206, 80, 36), (178, 58, 30), (146, 42, 26)]
ACID = [(178, 208, 84), (158, 188, 72), (136, 166, 60), (112, 142, 50), (90, 116, 40)]
FUEL = [(214, 164, 76), (196, 148, 62), (176, 130, 50), (152, 110, 40), (126, 90, 32)]
PAPER = [(238, 234, 226), (224, 218, 206), (208, 200, 186), (190, 180, 164), (170, 158, 142)]
GLASSY = [(206, 234, 244), (188, 222, 236), (168, 206, 226), (146, 188, 214), (124, 168, 200)]
# 透明玻璃专用：颜色接近无色，透不透明靠逐档 alpha 控制（见 GLASS_ALPHA）
GLASS = [(250, 253, 255), (226, 242, 250), (204, 228, 240), (178, 206, 224), (146, 176, 198)]
LEAF = [(118, 172, 96), (100, 152, 82), (84, 130, 68), (68, 108, 56), (52, 86, 46)]
METAL = [(196, 200, 208), (176, 180, 190), (156, 160, 172), (134, 138, 152), (112, 116, 132)]
SNOW = [(248, 250, 254), (240, 244, 250), (230, 236, 244), (218, 226, 238), (204, 214, 230)]


BEDROCK = [(186, 188, 190), (164, 166, 170), (138, 140, 146), (110, 112, 120), (82, 84, 92)]
OBSIDIAN = [(150, 158, 186), (112, 120, 152), (78, 84, 116), (52, 56, 84), (32, 34, 56)]
ICE = [(188, 220, 244), (172, 208, 238), (154, 194, 230), (136, 180, 222), (210, 236, 250)]
STRUCT = [(238, 248, 255), (132, 208, 238), (46, 74, 108), (30, 50, 78), (16, 28, 46)]

# ── 机制方块用的调色板（2026-11-30 补）────────────────────────────────
SPONGE = [(232, 214, 146), (216, 196, 126), (196, 176, 110), (172, 152, 92), (146, 126, 74)]
WET_SPONGE = [(150, 154, 122), (132, 138, 108), (114, 120, 92), (96, 102, 78), (78, 84, 64)]
PUMPKIN = [(242, 178, 80), (228, 160, 68), (210, 140, 58), (186, 120, 50), (160, 100, 44),
           # 第 6 档只给「雕纹」用：刻出来的洞得明显比暗部更黑，否则眼睛和嘴在 16px 下糊成噪点
           (92, 52, 26)]
IRON = [(226, 230, 236), (206, 210, 218), (184, 188, 198), (160, 164, 176), (136, 140, 152)]
COPPER = [(234, 162, 114), (218, 144, 98), (198, 124, 84), (174, 104, 70), (148, 86, 58)]
COPPER_EXPOSED = [(208, 158, 130), (190, 140, 114), (170, 122, 98), (148, 104, 84), (126, 88, 72)]
COPPER_WEATHERED = [(152, 170, 148), (136, 152, 132), (120, 134, 116), (102, 116, 100), (86, 98, 84)]
COPPER_OXIDIZED = [(126, 192, 170), (110, 174, 152), (94, 154, 134), (78, 132, 114), (64, 110, 96)]
OAK = [(164, 128, 84), (146, 112, 72), (128, 96, 60), (108, 80, 50), (90, 66, 42)]
CONC_WHITE = [(228, 228, 226), (212, 212, 210), (196, 196, 194), (178, 178, 176), (158, 158, 156)]
CONC_GRAY = [(150, 152, 154), (136, 138, 140), (122, 124, 126), (106, 108, 110), (90, 92, 94)]
CONC_RED = [(198, 98, 90), (182, 86, 80), (164, 76, 70), (144, 64, 60), (124, 54, 50)]
SANDSTONE = [(238, 224, 182), (224, 208, 166), (208, 192, 150), (190, 172, 132), (172, 154, 114)]
BASALT = [(98, 100, 110), (86, 88, 98), (74, 76, 86), (62, 64, 74), (50, 52, 62)]

# 2026-11-30 晚：可燃材质重做 + 两种新重力方块 + 铆接钢板
PLANK_WOOD = [(198, 156, 108), (180, 140, 94), (160, 122, 80), (140, 104, 66), (118, 86, 54)]
SLAG = [(236, 146, 88), (128, 122, 118), (104, 98, 96), (80, 76, 76), (58, 56, 58)]
LIME = [(248, 246, 238), (238, 234, 224), (226, 220, 208), (210, 202, 188), (192, 182, 166)]
RIVET = [(202, 208, 218), (176, 182, 194), (148, 154, 168), (116, 122, 136), (86, 92, 106)]



def m_structure(g):
    """结构方块：亮边框 + 内场 + 四角暗标。

    2026-11-30 起换成 m_structure2（带角标和发光核心），这里留作对照，不再被引用。
    """
    for i in range(T):
        g[0][i] = g[T - 1][i] = 0
        g[i][0] = g[i][T - 1] = 0
    for y in range(2, T - 2):
        for x in range(2, T - 2):
            g[y][x] = 2
    for (x, y) in ((2, 2), (T - 3, 2), (2, T - 3), (T - 3, T - 3)):
        for dy in range(2):
            for dx in range(2):
                g[y + dy][x + dx] = 4
    for y in range(7, 9):
        for x in range(7, 9):
            g[y][x] = 1


def m_ice(g, rng):
    """冰：两道短裂纹。"""
    for (x0, y0) in ((3, 3), (10, 9)):
        for k in range(5):
            x, y = x0 + k, y0 + (k % 3)
            if 0 <= x < T and 0 <= y < T:
                g[y][x] = 0


def dye_palette(hue):
    """染色纸调色板：同一色相 5 档，暗部往冷偏（降 R 升 B），亮部往黄偏。"""
    out = []
    for i, (v, sat) in enumerate(((0.86, 0.52), (0.78, 0.50), (0.68, 0.48),
                                  (0.58, 0.46), (0.46, 0.42))):
        r, g, b = colorsys.hsv_to_rgb(hue, sat, v)
        # 暗部往冷偏：蓝多加一点、红少加一点
        b_shift = (4 - i) * 6
        out.append((min(255, int(r * 255)), min(255, int(g * 255)),
                    min(255, int(b * 255 + b_shift))))
    return out


DYE_HUES = {
    "dye_red": 0.995, "dye_orange": 0.08, "dye_yellow": 0.13, "dye_green": 0.30,
    "dye_teal": 0.46, "dye_blue": 0.58, "dye_purple": 0.74, "dye_pink": 0.90,
    "dye_brown": 0.07, "dye_gray": 0.62, "dye_black": 0.62, "dye_white": 0.11,
}
DYE_VAL = {"dye_gray": (0.62, 0.52), "dye_black": (0.30, 0.26), "dye_white": (0.96, 0.86)}


def h(x, y, s=0):
    n = (x * 374761393 + y * 668265263 + s * 1442695041) & 0xFFFFFFFF
    n = (n ^ (n >> 13)) * 1274126177 & 0xFFFFFFFF
    return ((n ^ (n >> 16)) & 0xFFFF) / 65535.0


def px(img):
    return img.load()


# ── 通用颗粒层 ──────────────────────────────────────────────────────────


def grain_field(g, rng, base, which, count=None, vertical=0.0):
    """底色 + 颗粒。top 亮而少、side 多且竖拉、bottom 暗而大。"""
    b = {"top": 1, "side": 2, "bottom": 3}[which]
    for y in range(T):
        for x in range(T):
            g[y][x] = b

    n = count if count else {"top": 9, "side": 13, "bottom": 14}[which]
    tone_choice = {"top": (0, 1, 3), "side": (1, 3, 3, 0), "bottom": (3, 4, 4)}[which]
    steps = {"top": (3, 6), "side": (4, 8), "bottom": (5, 9)}[which]
    v = vertical if which == "side" else 0.0
    for _ in range(n):
        grain(g, rng.randrange(T), rng.randrange(T), rng.randrange(*steps),
              rng.choice(tone_choice), rng, v)


def grain(g, x0, y0, steps, tone, rng, vertical=0.0):
    x, y = x0 % T, y0 % T
    dx, dy = rng.choice(((1, 0), (-1, 0), (0, 1), (0, -1)))
    for _ in range(steps):
        g[y][x] = tone
        if rng.random() < 0.45 + vertical * 0.35:
            dx, dy = (0, rng.choice((1, -1))) if vertical > 0 else rng.choice(((1, 0), (-1, 0)))
        else:
            dx, dy = rng.choice(((1, 0), (-1, 0), (0, 1), (0, -1)))
        x = (x + dx) % T
        y = (y + dy) % T


def specks(g, n, tone, rng):
    for _ in range(n):
        g[rng.randrange(T)][rng.randrange(T)] = tone


def edges(g, which):
    """顶面最上一行提亮、底面最下一行压暗（同色相，不引白色）。"""
    if which == "top":
        for x in range(T):
            g[0][x] = max(0, g[0][x] - 1)
    elif which == "side":
        for x in range(T):
            g[0][x] = max(0, g[0][x] - 1)
            g[T - 1][x] = min(4, g[T - 1][x] + 1)


# ── 机制块与材质块的专属笔触（都只动序号，不碰颜色）────────────────────


def m_grass_side(g, rng):
    depth = [4 + rng.randrange(3) for _ in range(T)]
    for x in range(T):
        for y in range(depth[x]):
            g[y][x] = 1 + (x + y) % 2
        g[depth[x]][x] = 0
        if rng.random() < 0.5:
            g[(depth[x] + 1) % T][x] = 2


def m_grass_top(g, rng):
    for _ in range(10):
        x, y = rng.randrange(T), rng.randrange(T)
        g[y][x] = 0
        g[(y + 1) % T][x] = 4


def m_log_side(g):
    for x in range(T):
        if x % 3 == 0:
            for y in range(T):
                g[y][x] = 3 if (y + x) % 5 < 3 else 2


def m_log_top(g, rng):
    cx = cy = T // 2
    for ring in range(3, T // 2, 2):            # 年轮
        for a in range(0, 360, 15):
            x = cx + int(round(math.cos(math.radians(a)) * ring))
            y = cy + int(round(math.sin(math.radians(a)) * ring))
            if 0 <= x < T and 0 <= y < T:
                g[y][x] = 3 if ring % 4 == 3 else 2


def m_plank(g, rng):
    """木板：横向长板 + 木纹。

    原来每段中间还画竖缝、而且错开，两条拼起来就是一面砖墙 —— 远看像砖，
    自然读不出「木头」。木板只要横缝，竖缝最多一道，纹理顺着板子走。

    2026-11-30 晚改：加 rng 参数，木纹要随机长短才像木头。
    """
    for y in range(T):
        for x in range(T):
            g[y][x] = 2
    for y0 in (5, 10):                       # 两道横缝
        for x in range(T):
            g[y0][x] = 4
            g[y0 - 1][x] = 1 if x % 5 else 2
    for _ in range(12):                      # 木纹：沿横向的短线
        y = rng.choice([1, 2, 3, 7, 8, 9, 12, 13, 14])
        x0 = rng.randrange(T)
        for k in range(rng.randrange(3, 9)):
            g[y][(x0 + k) % T] = 3


def m_brick(g):
    for y0 in (0, 5, 10):
        for x in range(T):
            g[y0 + 4 if y0 + 4 < T else T - 1][x] = 4
    for row, y0 in enumerate((0, 5, 10)):
        off = 0 if row % 2 == 0 else 4
        for x in range(off, T, 8):
            for y in range(y0, min(y0 + 4, T)):
                g[y][x] = 4


def m_cobble(g, rng):
    """圆石：抖动种子 + 最近邻，缝在中线上（实验里验证过的那套）。"""
    seeds = []
    for gy in range(4):
        for gx in range(4):
            seeds.append((gx * 4 + 2 + rng.randint(-1, 1),
                          gy * 4 + 2 + rng.randint(-1, 1), rng.random()))
    for y in range(T):
        for x in range(T):
            ds = sorted(((x - sx) ** 2 + (y - sy) ** 2, t) for sx, sy, t in seeds)
            d1, t = ds[0]
            d2 = ds[1][0]
            if math.sqrt(max(0.0, d2 * d2 - d1 * d1)) < 0.9:
                g[y][x] = 4
            else:
                g[y][x] = min(4, max(0, int(t * 3) + (0 if d1 < 6 else 1)))


def m_water(g):
    for base in (3, 8, 13):
        for x in range(T):
            y = (base + int(round(math.sin(x * 0.6 + base) * 1.2))) % T
            g[y][x] = 0
            g[(y + 1) % T][x] = 4


def m_lava(g, rng):
    """熔线：亮线走两三条，但每条中间断开几像素，避免铁丝感。"""
    for i in range(3):
        y0 = rng.randrange(2, T - 2)
        y = y0
        gap_at = rng.randrange(4, 10)
        for x in range(T):
            if (x + gap_at) % 6 < 2:
                y = max(1, min(T - 2, y + rng.choice((-1, 0, 1))))
                continue
            g[y][x] = 0
            g[(y + 1) % T][x] = 4


def m_acid(g, rng):
    for (cx, cy, r) in ((5, 6, 2), (10, 10, 2), (8, 3, 1)):
        for a in range(0, 360, 12):
            x = cx + int(round(math.cos(math.radians(a)) * r))
            y = cy + int(round(math.sin(math.radians(a)) * r))
            if 0 <= x < T and 0 <= y < T:
                g[y][x] = 0
        g[cy][cx] = 4


def m_fuel(g, rng):
    """燃料：油膜三段反光 + 液面折痕 + 底部沉色。"""
    for i, (y, tone) in enumerate(((5, 0), (8, 1), (11, 3))):
        for x in range(2 + i, min(T - 2, 10 + i)):
            g[y][x] = tone
    for x in range(2, T - 2):
        y = 3 + int(round(math.sin(x * 0.8) * 0.9))
        g[y][x] = 0
        g[(y + 1) % T][x] = 4
    for x in range(2, T - 2):
        g[T - 2][x] = 4


def m_hazard(g):
    for y in range(T):
        for x in range(T):
            if ((x + y) // 3) % 2 == 0:
                g[y][x] = 4


def m_explosive(g):
    m_hazard(g)


def m_fuse(g, rng):
    for y in range(T):
        for x in range(T):
            if ((x + y) // 2) % 2 == 0:
                g[y][x] = 0
            else:
                g[y][x] = 4


def m_leaf(g, rng):
    for y in range(3, T - 2):
        g[y][T // 2] = 3 if y % 3 else 4        # 中脉
    for y in (5, 8, 11):                        # 侧脉
        for k in range(3):
            if T // 2 - 1 - k >= 0:
                g[y + (k % 2)][T // 2 - 1 - k] = 4
            g[y + (k % 2)][T // 2 + 1 + k] = 4
    for x in range(3, T - 3):
        g[2][x] = 0


def m_glass_border(g):
    for x in range(T):
        g[0][x] = 0
        g[T - 1][x] = 1
    for y in range(T):
        g[0 if False else y][0] = 0
        g[y][T - 1] = 1


def m_crystal(g):
    for i in range(3):
        for x in range(4 + i, 12 - i):
            g[4 + i][x] = 0 if i == 0 else 1
            g[11 - i][x] = 4


def m_glow(g):
    for y in range(6, 10):
        for x in range(6, 10):
            g[y][x] = 0
    for (x, y) in ((5, 7), (10, 7), (7, 5), (7, 10)):
        g[y][x] = 1


def m_foil(g):
    for i in range(2, T - 2, 4):
        for x in range(2, T - 2):
            g[(i + x) % T][x] = 1 if (x + i) % 3 else 3


def m_snow(g, rng):
    for (cx, cy) in ((5, 5), (10, 9), (8, 12)):
        for d in (-1, 0, 1):
            g[cy][cx + d] = 0
        g[cy - 1][cx] = 0
        g[cy + 1][cx] = 0


def m_ash(g, rng):
    specks(g, 10, 3, rng)
    specks(g, 6, 1, rng)


# ── 2026-11-30 补的机制方块笔触 ─────────────────────────────────────────

def m_pores(g, rng):
    """海绵：一堆孔洞。孔用最暗两档、孔口上方补一格高光，才有「凹进去」的感觉。"""
    for _ in range(9):
        cx, cy = rng.randrange(1, T - 1), rng.randrange(1, T - 1)
        g[cy][cx] = 4
        if rng.random() < 0.65 and cx + 1 < T:
            g[cy][cx + 1] = 4
        if rng.random() < 0.65 and cy + 1 < T:
            g[cy + 1][cx] = 4
        g[cy - 1][cx] = 0


def m_observer(g):
    """侦测器：方形镜片 + 外框 + 一点反光。远看是「一块带眼睛的暗石头」。"""
    for y in range(3, T - 3):
        for x in range(3, T - 3):
            g[y][x] = 2
    for y in range(4, T - 4):
        for x in range(4, T - 4):
            g[y][x] = 1
    for y in range(5, T - 5):
        for x in range(5, T - 5):
            g[y][x] = 5
    g[6][6] = 0          # 镜片反光
    g[T - 4][T - 4] = 4  # 右下角螺丝


def m_pumpkin_ribs(g):
    """南瓜：竖棱。棱线压暗、棱间提亮，顶部再压一条亮边。"""
    for x in (3, 7, 11):
        for y in range(T):
            g[y][x] = min(4, g[y][x] + 1)
    for x in (5, 9, 13):
        for y in range(1, T - 1):
            g[y][x] = max(0, g[y][x] - 1)
    for x in range(1, T - 1):
        g[0][x] = 0


def m_pumpkin_face(g):
    """雕纹南瓜：南瓜棱 + 三角眼 + 锯齿嘴。

    刻痕用调色板第 6 档（比暗部更黑），不这么干的话在 16px 下就是几粒噪点 ——
    第一版用的第 5 档，放大看还行，实际贴到方块上完全看不出是张脸。
    """
    m_pumpkin_ribs(g)
    for (ex, ey) in ((3, 4), (12, 4)):
        for dy in range(4):
            for dx in range(-dy, dy + 1):
                x, y = ex + dx, ey + dy
                if 0 <= x < T and 0 <= y < T:
                    g[y][x] = 5
    for x in range(3, 13):
        y = 10 + (1 if (x // 2) % 2 else 0)
        if y < T:
            g[y][x] = 5
            if y + 1 < T:
                g[y + 1][x] = 5


def m_bevel(g):
    """金属块：内嵌一圈斜面 —— 左上提亮、右下压暗，四角各一颗铆钉。"""
    for i in range(1, T - 1):
        g[1][i] = max(0, g[1][i] - 1)
        g[i][1] = max(0, g[i][1] - 1)
        g[T - 2][i] = min(4, g[T - 2][i] + 1)
        g[i][T - 2] = min(4, g[i][T - 2] + 1)
    for (x, y) in ((3, 3), (T - 4, 3), (3, T - 4), (T - 4, T - 4)):
        g[y][x] = 0


def m_patina(g, rng):
    """铜锈：亮暗两种斑点交错，做出「氧化斑驳」而不是均匀换色。"""
    specks(g, 16, 0, rng)
    specks(g, 14, 4, rng)
    specks(g, 8, 1, rng)


def m_sandstone(g):
    """砂岩：横向层理，一道压暗一道提亮。"""
    for y in range(T):
        if y % 5 == 1:
            for x in range(T):
                g[y][x] = min(4, g[y][x] + 1)
        elif y % 5 == 3:
            for x in range(T):
                g[y][x] = max(0, g[y][x] - 1)


def m_basalt(g):
    """玄武岩：竖向柱状节理，缝每隔四像素一条，中间断开几格避免「栅栏感」。"""
    for x in range(2, T - 1, 4):
        for y in range(T):
            if (y + x) % 7 < 5:
                g[y][x] = min(4, g[y][x] + 1)
    for x in range(4, T - 1, 4):
        for y in range(0, T, 3):
            g[y][x] = max(0, g[y][x] - 1)


def m_structure2(g):
    """结构方块：深蓝底 + 近白四角角标 + 中间一块发光核心。

    为什么这么画：整张表其它方块都是「材质」（噪点、条纹、节理），只有它是
    「绘图板上的选区框」—— 几何图形在满屏噪点里最扎眼，这是它能当记忆点的原因。
    旧版只是亮边框 + 四角暗标，和普通石板没拉开距离（2026-11-30 用户反馈）。
    """
    for y in range(T):
        for x in range(T):
            g[y][x] = 2

    for i in range(T):                       # 外框
        g[0][i] = g[T - 1][i] = 4
        g[i][0] = g[i][T - 1] = 4

    for k in range(1, 5):                    # 四个角标，1px 粗的 L
        g[1][k] = g[k][1] = 0
        g[1][T - 1 - k] = g[k][T - 2] = 0
        g[T - 2][k] = g[T - 1 - k][1] = 0
        g[T - 2][T - 1 - k] = g[T - 1 - k][T - 2] = 0

    for y in range(6, 10):                   # 发光核心
        for x in range(6, 10):
            g[y][x] = 0
    for y in range(7, 9):
        for x in range(7, 9):
            g[y][x] = 1

    for (x, y) in ((6, 7), (6, 8), (9, 7), (9, 8), (7, 6), (8, 6), (7, 9), (8, 9)):
        g[y][x] = 1                          # 核心四边的刻度


def m_glass_pane(g):
    """玻璃：中间几乎全透，只留一圈边和两道斜向反光。

    以前是整格 150 alpha 的淡青色块，贴在方块上像一块磨砂塑料。
    真正的玻璃靠「边框 + 反光」表达存在感，body 越透明越像玻璃。
    """
    for y in range(T):
        for x in range(T):
            g[y][x] = 2

    for i in range(T):                       # 外框：不透明的那一圈
        g[0][i] = g[T - 1][i] = 4
        g[i][0] = g[i][T - 1] = 4
    for i in range(1, T - 1):                # 内圈淡边
        g[1][i] = 3
        g[i][1] = 3

    for k in range(7):                       # 主反光：斜 45°，不跨到对面，免得两块面叠成 X
        x, y = 3 + k, 11 - k
        if 0 <= x < T and 0 <= y < T:
            g[y][x] = 0
    for k in range(4):                       # 副反光：和主反光平行，弱一档
        x, y = 8 + k, 11 - k
        if 0 <= x < T and 0 <= y < T:
            g[y][x] = 1


def m_rebar(g, rng):
    """钢筋混凝土：混凝土骨料 + 一道横筋、一道竖筋。

    别画成完整井字：四格均分的网格在 16px 下会读成「瓷砖 / 巧克力」，
    少画一半反而更像浇筑面里露出来的钢筋。
    """
    for y in range(T):
        for x in range(T):
            g[y][x] = 2
    specks(g, 26, 3, rng)
    specks(g, 16, 1, rng)
    specks(g, 6, 4, rng)
    for x in range(T):                       # 横筋
        g[5][x] = 4
        g[6][x] = 3
    for y in range(T):                       # 竖筋
        g[y][10] = 4
        g[y][11] = 3
    for (x, y) in ((10, 5), (10, 6), (11, 5), (11, 6)):
        g[y][x] = 0                          # 绑扎点的亮头


def m_quench(g, rng):
    """淬火钢：斜向的青蓝回火带 + 细碎冷光，硬而冷。"""
    for y in range(T):
        for x in range(T):
            g[y][x] = 2
    for y in range(T):
        for x in range(T):
            d = (x - y) % 7
            if d == 0:
                g[y][x] = 1
            elif d == 3:
                g[y][x] = 3
    specks(g, 10, 4, rng)
    specks(g, 6, 0, rng)


def m_paper(g, rng):
    """纸张：横向纤维 + 一道折痕。

    原来只有一层均匀颗粒，白得跟石板/雪一个样 —— 用户说「看不出是易燃品」，
    根子就在这里：纸的特征是纤维和折痕，不是噪点。
    """
    for y in range(T):
        for x in range(T):
            g[y][x] = 2
    for _ in range(28):                      # 纤维：一像素高的短横线
        y = rng.randrange(T)
        x0 = rng.randrange(T)
        tone = 1 if rng.random() < 0.62 else 0
        for k in range(rng.randrange(2, 7)):
            g[y][(x0 + k) % T] = tone
    for k in range(T - 3):                   # 折痕：一侧亮、一侧暗
        x, y = 3 + k, 2 + k // 2
        if x < T and y < T - 1:
            g[y][x] = 0
            g[y + 1][x] = 3


def m_cardboard(g, rng):
    """板纸：细密的瓦楞点阵 + 上下压暗的切口。"""
    for y in range(T):
        for x in range(T):
            g[y][x] = 2
    for y in range(1, T - 1):
        for x in range(2, T - 2, 3):
            # 明暗差收窄一档：3/1 的对比在 16px 下看着像织布，2/1 才像压扁的瓦楞
            g[y][x] = 2 if (y % 4) < 2 else 1
    for x in range(T):
        g[0][x] = 3
        g[T - 1][x] = 4


def m_corrugated(g):
    """瓦楞纸：明显的竖向波浪。

    原来借的是 log_side（木纹竖线），远看就是一块木头，所以才「不像易燃品」。
    """
    for y in range(T):
        shift = 1 if math.sin(y * 0.9) > 0 else 0
        for x in range(T):
            g[y][x] = 1 if ((x + shift) % 4) < 2 else 3
    for x in range(T):
        g[0][x] = 2
        g[T - 1][x] = 4


def m_rivets(g):
    """铆接钢板：中间一道拼缝，四周一圈铆钉（每颗带一格投影）。"""
    for y in range(T):
        for x in range(T):
            g[y][x] = 2
    for x in range(T):                       # 拼缝
        g[7][x] = 4
        g[8][x] = 1
    for (x, y) in ((2, 2), (7, 2), (12, 2), (2, 6), (12, 6),
                   (2, 13), (7, 13), (12, 13)):
        g[y][x] = 0                          # 铆钉头
        if y + 1 < T:
            g[y + 1][x] = 4                  # 投影


def m_slag(g, rng):
    """矿渣：冷灰底上散几点余温的橙红，像刚出炉的炉渣。"""
    for y in range(T):
        for x in range(T):
            g[y][x] = 2
    specks(g, 16, 3, rng)
    specks(g, 10, 4, rng)
    for _ in range(7):                       # 余温
        g[rng.randrange(T)][rng.randrange(T)] = 0



MOTIFS = {
    "grass_side": m_grass_side, "grass_top": m_grass_top,
    "log_side": m_log_side, "log_top": m_log_top,
    "plank": m_plank, "brick": m_brick, "cobble": m_cobble,
    "water": m_water, "lava": m_lava, "acid": m_acid, "fuel": m_fuel,
    "hazard": m_hazard, "explosive": m_explosive, "fuse": m_fuse,
    "leaf": m_leaf, "glass_border": m_glass_border, "crystal": m_crystal,
    "glow": m_glow, "foil": m_foil, "snow": m_snow, "ash": m_ash,
    # 2026-11-30：机制方块
    "pores": m_pores, "observer": m_observer, "pumpkin_ribs": m_pumpkin_ribs,
    "pumpkin_face": m_pumpkin_face, "bevel": m_bevel, "patina": m_patina,
    "sandstone": m_sandstone, "basalt": m_basalt,
    # 2026-11-30：结构方块 / 玻璃 / 两个改名方块的专属笔触
    "structure2": m_structure2, "glass_pane": m_glass_pane,
    "rebar": m_rebar, "quench": m_quench,
    # 2026-11-30 晚：可燃材质 + 两种重力方块 + 铆接钢板
    "paper": m_paper, "cardboard": m_cardboard, "corrugated": m_corrugated,
    "rivets": m_rivets, "slag": m_slag,
}

# ── 方块表（和 blocks.json 一一对应）────────────────────────────────────
# (name, cn, tags, palette, alpha, marks{top/side/bottom})


def B(name, cn, tags="", pal=STONE, alpha=255, marks=None, sfx=None):
    return dict(name=name, cn=cn, tags=[t for t in tags.split(",") if t],
                pal=pal, alpha=alpha, sfx=sfx,
                marks=marks or {"top": "plain", "side": "plain", "bottom": "plain"})


BLOCKS = [
    B("stone", "石", "", STONE, marks={"side": "plain"}),
    B("stone_smooth", "磨光石", "", STONE),
    B("cobble", "圆石", "", STONE, marks={"side": "cobble", "top": "cobble"}),
    B("slate", "板岩", "", [(110, 112, 122), (98, 100, 112), (86, 88, 102), (74, 76, 90), (62, 64, 78)], sfx="stone"),
    B("marble", "大理石", "", [(216, 214, 210), (200, 198, 194), (184, 182, 178), (168, 166, 164), (152, 150, 148)], sfx="stone"),
    B("granite", "花岗岩", "", [(164, 148, 140), (148, 132, 124), (132, 116, 108), (116, 100, 92), (100, 84, 78)],
      marks={"side": "cobble", "top": "cobble"}),
    B("brick", "砖", "", [(178, 118, 100), (160, 104, 88), (142, 90, 76), (124, 76, 64), (106, 62, 52)],
      marks={"side": "brick", "top": "brick"}),
    B("tile", "瓷砖", "", [(172, 178, 180), (156, 162, 166), (140, 146, 152), (124, 130, 138), (108, 114, 124)],
      marks={"side": "brick", "top": "brick"}),
    B("soil", "土", "", DIRT),
    B("grass", "草", "", DIRT, marks={"top": "grass_top", "side": "grass_side"}),
    B("clay", "黏土", "", [(186, 148, 122), (170, 134, 108), (154, 120, 96), (138, 106, 84), (122, 92, 72)], sfx="gravel"),
    B("mud", "泥", "", [(118, 96, 74), (104, 84, 64), (90, 72, 56), (76, 60, 48), (62, 48, 40)], sfx="gravel"),
    B("gravel", "砾石", "gravity", GRAVEL),
    B("ash", "灰", "", [(122, 120, 118), (110, 108, 106), (98, 96, 96), (86, 84, 86), (74, 72, 76)],
      marks={"side": "ash", "top": "ash"}),
    B("sand", "沙", "gravity", SAND),
    B("dust", "粉尘", "gravity", [(216, 210, 198), (202, 196, 184), (188, 182, 170), (174, 168, 158), (160, 154, 146)], sfx="sand"),
    B("salt", "盐", "gravity", SNOW),
    B("snow", "雪", "", SNOW, marks={"side": "snow", "top": "snow"}),
    B("water", "水", "liquid", WATER, 208, marks={"side": "water", "top": "water", "bottom": "water"}),
    B("lava", "岩浆", "liquid,melt:slate", LAVA, 246, marks={"side": "lava", "top": "lava", "bottom": "lava"}),
    B("acid", "酸", "liquid", ACID, 218, marks={"side": "acid", "top": "acid", "bottom": "acid"}),
    B("fuel", "燃料", "flammable,liquid", FUEL, 238, marks={"side": "fuel", "top": "fuel", "bottom": "fuel"}),
    B("glow", "辉光液", "glow", [(252, 236, 176), (246, 224, 152), (238, 208, 128), (226, 188, 104), (212, 168, 84)],
      240, marks={"side": "glow", "top": "glow", "bottom": "glow"}),
    B("paper_kraft", "纸张", "flammable", PAPER,
      marks={"side": "paper", "top": "paper", "bottom": "paper"}),
    B("cardboard", "板纸", "flammable", [(206, 178, 136), (192, 164, 122), (178, 150, 110), (162, 134, 96), (146, 118, 84)],
      marks={"side": "cardboard", "top": "cardboard", "bottom": "cardboard"}, sfx="wood"),
    B("corrugated", "瓦楞纸", "flammable", [(190, 164, 126), (176, 150, 114), (162, 136, 102), (148, 122, 90), (134, 108, 78)],
      marks={"side": "corrugated", "top": "corrugated", "bottom": "corrugated"}),
    B("plank", "木板", "flammable", PLANK_WOOD,
      marks={"side": "plank", "top": "plank", "bottom": "plank"}),
    B("log", "原木", "flammable", LOG, marks={"side": "log_side", "top": "log_top", "bottom": "log_top"}),
    B("leaf", "叶", "flammable", LEAF, 240, marks={"side": "leaf", "top": "leaf"}),
    B("hazard", "警示板", "", [(238, 190, 96), (222, 174, 84), (204, 156, 72), (186, 138, 62), (168, 120, 52)],
      marks={"side": "hazard", "top": "hazard", "bottom": "hazard"}),
    B("explosive", "炸药", "explosive", [(208, 68, 58), (190, 58, 50), (172, 50, 44), (152, 42, 38), (132, 34, 32)],
      marks={"side": "explosive", "top": "explosive", "bottom": "explosive"}),
    B("fuse", "引线", "fuse", [(196, 164, 122), (178, 146, 106), (158, 128, 92), (138, 110, 78), (118, 92, 64)],
      marks={"side": "fuse", "top": "fuse", "bottom": "fuse"}),
    B("lamp", "灯", "glow", [(248, 240, 200), (240, 230, 186), (230, 218, 170), (218, 204, 154), (204, 188, 138)],
      marks={"side": "glow", "top": "glow", "bottom": "glow"}),
    B("foil", "铝箔", "", METAL, marks={"side": "foil", "top": "foil", "bottom": "foil"}),
    B("paper_roll", "纸卷", "flammable", PAPER, marks={"side": "log_side", "top": "plain", "bottom": "plain"}),
    B("kraft_tape", "胶带", "", [(222, 196, 150), (208, 182, 136), (194, 168, 122), (178, 152, 108), (162, 136, 94)],
      210),
    B("wax_paper", "蜡纸", "", [(236, 228, 206), (224, 216, 194), (212, 202, 182), (198, 188, 168), (184, 174, 156)],
      190),
    # 玻璃：逐档 alpha —— 反光最实（196）、中间几乎全透（88）、边框居中（168）。
    # max 压在 200 以内是有意的：生成器把「min<120 且 max>200」判成镂空（alpha test），
    # 那样中间的低 alpha 会被整块裁掉，玻璃直接变成空框
    B("glass", "玻璃", "", GLASS, [150, 120, 56, 42, 200],
      marks={"side": "glass_pane", "top": "glass_pane", "bottom": "glass_pane"}),
    B("frosted", "磨砂玻璃", "", GLASSY, 165),
    B("stained_red", "红彩玻", "", [(226, 148, 148), (210, 132, 132), (192, 116, 118), (172, 100, 104), (152, 84, 90)],
      150, marks={"side": "glass_border", "top": "glass_border", "bottom": "glass_border"}),
    B("stained_blue", "蓝彩玻", "", [(150, 178, 226), (136, 162, 210), (122, 146, 192), (108, 130, 174), (94, 114, 156)],
      150, marks={"side": "glass_border", "top": "glass_border", "bottom": "glass_border"}),
    B("crystal", "水晶", "glow", [(160, 220, 218), (144, 202, 202), (128, 182, 186), (112, 162, 168), (96, 142, 150)],
      220, marks={"side": "crystal", "top": "crystal", "bottom": "crystal"}),
    # 两个「炸不掉」的方块改成现实里真抗爆的材料，名字也不再借 MC 的：
    #   钢筋混凝土 —— 消除时钉在原地（重、砸不动），现实里是抗爆结构的骨架；
    #   淬火钢     —— 抗爆，且岩浆遇水急冷正好是「淬火」，产物就顺势叫这个。
    B("reinforced_concrete", "钢筋混凝土", "anchor", BEDROCK,
      marks={"side": "rebar", "top": "rebar", "bottom": "rebar"}, sfx="stone"),
    B("quenched_steel", "淬火钢", "", OBSIDIAN,
      marks={"side": "quench", "top": "quench", "bottom": "quench"}, sfx="metal"),
    B("ice", "冰", "", ICE, 190, marks={"side": "ice", "top": "ice", "bottom": "ice"}),
    B("structure_block", "结构方块", "", STRUCT,
      marks={"side": "structure2", "top": "structure2", "bottom": "structure2"}),
]
for dye, hue in DYE_HUES.items():
    cn = {"red": "红", "orange": "橙", "yellow": "黄", "green": "绿", "teal": "青",
          "blue": "蓝", "purple": "紫", "pink": "粉", "brown": "棕",
          "gray": "灰", "black": "黑", "white": "白"}[dye[4:]]
    BLOCKS.append(B(dye, cn + "纸", "flammable", dye_palette(hue)))


# ── 2026-11-30：补回机制方块 ───────────────────────────────────────────
# 换皮肤时整张表按「材质」重做了一遍，MC 专属的机制方块被去掉了，但代码里的玩法
# 一直留着（只是找不到方块，自动休眠）。补回来就自动醒：
#   pumpkin / carved_pumpkin + iron_block / copper_* → Golem.cs 的傀儡召唤
#   observer                                        → Observer.cs 的点火
#   sponge / wet_sponge                             → Sponge.cs 的吸水
#   *_concrete_powder                               → Gravity.cs 的混凝土下落
#   oak_log                                         → 傀儡退场时用的碎屑粒子
#
# 一律追加在表尾：方块编号会被写进存档，插在中间会让旧存档整体错位。

BLOCKS.extend([
    B("sponge", "海绵", "", SPONGE,
      marks={"side": "pores", "top": "pores", "bottom": "pores"}, sfx="sand"),
    B("wet_sponge", "湿海绵", "", WET_SPONGE,
      marks={"side": "pores", "top": "pores", "bottom": "pores"}, sfx="water"),
    B("observer", "侦测器", "", STONE,
      marks={"side": "observer", "top": "plain", "bottom": "plain"}, sfx="stone"),
    B("pumpkin", "南瓜", "", PUMPKIN,
      marks={"side": "pumpkin_ribs", "top": "pumpkin_ribs", "bottom": "pumpkin_ribs"},
      sfx="grass"),
    B("carved_pumpkin", "雕纹南瓜", "", PUMPKIN,
      marks={"side": "pumpkin_face", "top": "pumpkin_ribs", "bottom": "pumpkin_ribs"},
      sfx="grass"),
    B("iron_block", "铁块", "", IRON,
      marks={"side": "bevel", "top": "bevel", "bottom": "bevel"}, sfx="metal"),
    B("copper_block", "铜块", "", COPPER,
      marks={"side": "bevel", "top": "bevel", "bottom": "bevel"}, sfx="metal"),
    B("exposed_copper", "斑驳铜块", "", COPPER_EXPOSED,
      marks={"side": "patina", "top": "patina", "bottom": "patina"}, sfx="metal"),
    B("weathered_copper", "锈蚀铜块", "", COPPER_WEATHERED,
      marks={"side": "patina", "top": "patina", "bottom": "patina"}, sfx="metal"),
    B("oxidized_copper", "氧化铜块", "", COPPER_OXIDIZED,
      marks={"side": "patina", "top": "patina", "bottom": "patina"}, sfx="metal"),
    B("oak_log", "橡木原木", "flammable", OAK,
      marks={"side": "log_side", "top": "log_top", "bottom": "log_top"}, sfx="wood"),
    B("white_concrete_powder", "白混凝土粉末", "gravity", CONC_WHITE, sfx="sand"),
    B("gray_concrete_powder", "灰混凝土粉末", "gravity", CONC_GRAY, sfx="sand"),
    B("red_concrete_powder", "红混凝土粉末", "gravity", CONC_RED, sfx="sand"),
    B("sandstone", "砂岩", "", SANDSTONE,
      marks={"side": "sandstone", "top": "sandstone", "bottom": "sandstone"}, sfx="stone"),
    B("basalt", "玄武岩", "", BASALT,
      marks={"side": "basalt", "top": "basalt", "bottom": "basalt"}, sfx="stone"),
    # 2026-11-30 晚：再补两种重力方块 + 一个「钉住」的铆接钢板
    B("slag", "矿渣", "gravity", SLAG,
      marks={"side": "slag", "top": "slag", "bottom": "slag"}, sfx="gravel"),
    B("lime", "石灰粉", "gravity", LIME, sfx="sand"),
    B("riveted_plate", "铆接钢板", "anchor", RIVET,
      marks={"side": "rivets", "top": "rivets", "bottom": "rivets"}, sfx="metal"),
])


# 音效组：没在 B() 里单独指定的走这张表（组名必须出现在 BlockSfxData.Groups 里）
SFX = {
    "stone": "stone", "stone_smooth": "stone", "cobble": "stone", "slate": "stone",
    "marble": "stone", "granite": "stone", "brick": "stone", "tile": "stone",
    "soil": "gravel", "grass": "grass", "clay": "gravel", "mud": "gravel",
    "gravel": "gravel", "ash": "gravel", "sand": "sand", "dust": "sand", "salt": "snow",
    "snow": "snow", "water": "water", "lava": "lava", "acid": "water",
    "fuel": "water", "glow": "glass", "paper_kraft": "wood", "cardboard": "wood",
    "corrugated": "wood", "plank": "wood", "log": "wood", "leaf": "grass",
    "hazard": "stone", "explosive": "grass", "fuse": "wood", "lamp": "glass",
    "foil": "metal", "paper_roll": "wood", "kraft_tape": "wood", "wax_paper": "wood",
    "glass": "glass", "frosted": "glass", "stained_red": "glass",
    "stained_blue": "glass", "crystal": "crystal",
    "reinforced_concrete": "stone", "structure_block": "stone",
    "quenched_steel": "metal", "ice": "glass",
    # 机制方块（B() 里也写了同样的值，这里留一份方便对照）
    "sponge": "sand", "wet_sponge": "water", "observer": "stone",
    "pumpkin": "grass", "carved_pumpkin": "grass",
    "iron_block": "metal", "copper_block": "metal", "exposed_copper": "metal",
    "weathered_copper": "metal", "oxidized_copper": "metal", "oak_log": "wood",
    "white_concrete_powder": "sand", "gray_concrete_powder": "sand",
    "red_concrete_powder": "sand", "sandstone": "stone", "basalt": "stone",
    "slag": "gravel", "lime": "sand", "riveted_plate": "metal",
}

# ── 组装 ────────────────────────────────────────────────────────────────


def make_face(spec, which, salt):
    pal = spec["pal"]
    alpha = spec["alpha"]
    rng = random.Random(salt)
    g = [[0] * T for _ in range(T)]
    mark = spec["marks"].get(which, "plain")

    if mark == "cobble":
        m_cobble(g, rng)
    else:
        grain_field(g, rng, pal, which)
        fn = MOTIFS.get(mark)
        if fn:
            fn(g, rng) if mark in ("grass_side", "grass_top", "log_top",
                                   "m_lava", "lava", "acid", "fuel", "ash",
                                   "leaf", "fuse") and False else None
            # 带参数的图案单独处理
        # 统一调用：需要 rng 的传 rng
        fn2 = MOTIFS.get(mark)
        if fn2:
            import inspect
            try:
                needs_rng = "rng" in inspect.signature(fn2).parameters
            except Exception:
                needs_rng = False
            if needs_rng:
                fn2(g, rng)
            else:
                fn2(g)
        # 自带完整构图（选区框 / 玻璃边）的图案不补边：edges 会改掉顶行和底行，
        # 把刚画好的边框弄断
        if mark not in ("structure2", "glass_pane"):
            edges(g, which)

    img = Image.new("RGBA", (T, T), (0, 0, 0, 0))
    p = px(img)
    for y in range(T):
        for x in range(T):
            r, gg, b = pal[g[y][x]]
            # alpha 可以是单个数字，也可以是「按调色板档位给的一串」：
            # 玻璃要「亮的反光不透明、中间几乎全透」，只能逐档控制
            a = alpha[g[y][x]] if isinstance(alpha, (list, tuple)) else alpha
            p[x, y] = (r, gg, b, a)
    return img


def build():
    cell = SIZE + PAD * 2
    total = len(BLOCKS) * 3
    rows = (total + COLS - 1) // COLS
    atlas = Image.new("RGBA", (COLS * cell, rows * cell), (0, 0, 0, 0))
    tiles = {}
    idx = 0
    for bi, spec in enumerate(BLOCKS):
        faces = []
        for f, which in enumerate(("top", "side", "bottom")):
            im = make_face(spec, which, 900 + bi * 10 + f)
            im = finish(spec, f, bi, im)
            padded = np.pad(np.asarray(im), ((PAD,PAD),(PAD,PAD),(0,0)), mode="edge")
            atlas.paste(Image.fromarray(padded), ((idx % COLS) * cell, (idx // COLS) * cell))
            faces.append(im)
            idx += 1
        tiles[spec["name"]] = faces
    return atlas, tiles, idx


def preview(tiles, scale=3):
    gap = 8
    cols = 9
    names = [b["name"] for b in BLOCKS]
    rows = (len(names) + cols - 1) // cols
    fw = SIZE * scale
    w = gap + cols * (fw + gap)
    h = gap + rows * (fw + gap)
    sheet = Image.new("RGB", (w, h), (26, 24, 28))
    for i, name in enumerate(names):
        side = tiles[name][1]
        big = side.resize((fw, fw), Image.NEAREST)
        x = gap + (i % cols) * (fw + gap)
        y = gap + (i // cols) * (fw + gap)
        sheet.paste(big, (x, y), big)
    return sheet


def cubes(tiles):
    """Orthographic preview with two different side lights."""
    sheet = Image.new("RGB", (11*112+16, 7*118+16), "#171c29")
    y, x = np.indices((96,96))
    u, v = x/48, y/48
    for i, (top, side, _) in enumerate(tiles.values()):
        cube = np.zeros((96,96,4), dtype=np.uint8)
        for face, a, b, light in [
            (top, v+u/2-.5, v-u/2+.5, 1.06),
            (side, u, v-u/2-.5, .94),
            (side, u-1, v+u/2-1.5, .72),
        ]:
            use = (a>=0)&(a<1)&(b>=0)&(b<1)
            pixels = np.asarray(face)[(b[use]*SIZE).astype(int),(a[use]*SIZE).astype(int)]
            cube[use] = np.clip(pixels*[light,light,light,1],0,255)
        tile = Image.fromarray(cube)
        sheet.paste(tile,(16+i%11*112,18+i//11*118),tile)
    return sheet


def wall(tiles, layout):
    DX, DY = 10, 10
    cols = len(layout[0])
    w = cols * SIZE + DX + 12
    h = len(layout) * (SIZE + DY) + 12
    sheet = Image.new("RGB", (w, h), (26, 24, 28))
    for row in range(len(layout) - 1, -1, -1):
        for col in range(cols):
            name = layout[row][col]
            faces = tiles.get(name) or tiles["stone"]
            top, side, bottom = faces
            x = 6 + col * SIZE
            y = 6 + row * (SIZE + DY)
            t2 = top.resize((SIZE, DY), Image.LANCZOS)
            s2 = side.resize((DX, SIZE + DY), Image.LANCZOS)
            sheet.paste(t2, (x, y), t2)
            sheet.paste(s2, (x + SIZE, y + DY), s2)
            sheet.paste(side, (x, y + DY), side)
    return sheet


def emit_csharp(out_dir, faces_by_block):
    """从图集像素反推透明/镂空标记，并生成 C# 数据文件 BlockCatalogData.cs。

    面序号顺序（和 BlockCatalog.BuildBlocks 的约定一致）：
        0=Up(顶) 1=Down(底) 2=North 3=South 4=East 5=West（四面墙共用侧面）
    """
    cols, rows = COLS, (len(BLOCKS) * 3 + COLS - 1) // COLS
    cell = SIZE + PAD * 2
    lines = []
    lines.append("// 由 tools/build_substrata_atlas.py 自动生成，不要手改。")
    lines.append("namespace MinecraftTetris")
    lines.append("{")
    lines.append("    public static class BlockCatalogData")
    lines.append("    {")
    lines.append("        public const int AtlasColumns = %d;" % cols)
    lines.append("        public const int AtlasRows = %d;" % rows)
    lines.append("        public const int TilePadding = %d;" % PAD)
    lines.append("        public const int TilePixels = %d;" % SIZE)
    lines.append("        public const int CellPixels = %d;" % (SIZE + PAD * 2))
    lines.append("")
    lines.append("        public static readonly string[] Names =")
    lines.append("        {")
    for b in BLOCKS:
        lines.append('            "%s",' % b["name"])
    lines.append("        };")
    lines.append("")
    lines.append("        public static readonly string[] NamesZh =")
    lines.append("        {")
    for b in BLOCKS:
        lines.append('            "%s",' % b["cn"])
    lines.append("        };")
    lines.append("")
    lines.append("        public static readonly string[] Tags =")
    lines.append("        {")
    for b in BLOCKS:
        lines.append('            "%s",' % ",".join(b["tags"]))
    lines.append("        };")
    lines.append("")
    lines.append("        public static readonly string[] SfxGroups =")
    lines.append("        {")
    for b in BLOCKS:
        sf = b.get("sfx") or SFX.get(b["name"], "stone")
        lines.append('            "%s",' % sf)
    lines.append("        };")
    lines.append("")
    lines.append("        public static readonly int[] FaceTiles =")
    lines.append("        {")
    face_idx = 0
    for b in BLOCKS:
        idxs = []
        for f in range(3):                     # top / side / bottom
            i = face_idx + f
            idxs.append(i)
        face_idx += 3
        top, bottom, side = idxs[0], idxs[2], idxs[1]
        lines.append("            %d, %d, %d, %d, %d, %d,   // %s"
                     % (top, bottom, side, side, side, side, b["name"]))
    lines.append("        };")
    lines.append("")
    lines.append("        public static readonly byte[] TransparentFlags =")
    lines.append("        {")
    trans = []
    cut = []
    for b in BLOCKS:
        imgs = faces_by_block[b["name"]]
        is_t = 0
        is_c = 0
        for im in imgs:
            alphas = im.getchannel("A").getextrema()
            if min(alphas) < 200:
                is_t = 1
            if min(alphas) < 120 and max(alphas) > 200:
                is_c = 1
        trans.append(is_t)
        cut.append(is_c)
    lines.append("            " + ", ".join(str(v) for v in trans) + ",")
    lines.append("        };")
    lines.append("")
    lines.append("        public static readonly byte[] CutoutFlags =")
    lines.append("        {")
    lines.append("            " + ", ".join(str(v) for v in cut) + ",")
    lines.append("        };")
    lines.append("    }")
    lines.append("}")

    path = os.path.join(root, "Assets", "Scripts", "Core", "BlockCatalogData.cs")
    with open(path, "w", encoding="utf-8") as f:
        f.write("\n".join(lines) + "\n")
    print("C# 数据已生成:", path)


if __name__ == "__main__":
    root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    out_dir = os.path.join(root, "Assets", "Art", "AtlasSubstrata")
    os.makedirs(out_dir, exist_ok=True)
    os.makedirs(os.path.join(root, "Logs"), exist_ok=True)

    atlas, tiles, total = build()
    atlas.save(os.path.join(out_dir, "atlas.png"))
    atlas.save(os.path.join(root, "Assets", "Resources", "atlas.png"))
    emit_csharp(out_dir, tiles)

    table = []
    for i, b in enumerate(BLOCKS):
        table.append({"id": i + 1, "name": b["name"], "cn": b["cn"], "tags": b["tags"]})
    with open(os.path.join(out_dir, "blocks.json"), "w", encoding="utf-8") as f:
        json.dump(table, f, ensure_ascii=False, indent=2)
    with open(os.path.join(out_dir, "blocks.txt"), "w", encoding="utf-8") as f:
        f.write("\n".join(b["name"] for b in BLOCKS) + "\n")

    preview(tiles).save(os.path.join(root, "Logs", "substrata_preview.png"))

    WALL = [
        ["grass", "grass", "grass", "grass", "grass", "grass", "grass", "grass", "grass"],
        ["soil", "soil", "soil", "clay", "mud", "soil", "soil", "soil", "soil"],
        ["stone", "stone", "cobble", "stone", "slate", "marble", "granite", "stone", "tile"],
        ["gravel", "gravel", "ash", "sand", "sand", "dust", "salt", "snow", "gravel"],
        ["plank", "plank", "log", "cardboard", "corrugated", "paper_kraft", "foil", "paper_roll", "kraft_tape"],
        ["hazard", "hazard", "explosive", "fuse", "lamp", "crystal", "glass", "frosted", "stained_blue"],
        ["water", "water", "fuel", "fuel", "acid", "acid", "lava", "lava", "glow"],
    ]
    wall(tiles, WALL).save(os.path.join(root, "Logs", "substrata_wall.png"))
    cubes(tiles).save(os.path.join(root, "Logs", "substrata_cubes.png"))
    print("图集 %dx%d，%d 块 x 3 面 = %d 张" % (atlas.width, atlas.height, len(BLOCKS), total))
