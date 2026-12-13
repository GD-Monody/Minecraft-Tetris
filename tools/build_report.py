"""按官方模板重排三级项目报告。

做法：拿模板文件当底（页面、样式、封面版式全是模板自带的），
只做三件事——填封面、删掉正文里的样例内容、把我们的正文按模板的
Heading 1/2/3 + Normal + Reference 样式逐段落进去，图插在对应位置。

用法：py -3 tools/build_report.py
"""

import os
import re
import shutil

from tencent_docx import Document
from tencent_docx.shared import Cm, Pt
from tencent_docx.enum.text import WD_ALIGN_PARAGRAPH

ROOT = r"D:\DeepSeek-Harness\MinecraftTetris"
TPL = os.path.join(ROOT, "交付材料", "模板", "虚拟现实导论-三级项目报告模板2026.docx")
OUT_DIR = os.path.join(ROOT, "交付材料", "重建")
OUT = os.path.join(OUT_DIR, "202511040287+鲍文凯+计算机25-6+三级项目报告.docx")
MD = os.path.join(ROOT, "交付材料", "报告正文-三级项目.md")
FIGS = os.path.join(ROOT, "交付材料", "截图", "报告用图")

TITLE_LINE1 = "层落：立体下落方块解谜"
TITLE_LINE2 = "设计与制作"
PROJECT = "层落：立体下落方块解谜"

ABSTRACT = ("本项目设计并实现了一款把下落式方块玩法搬进三维场地的交互系统《层落》。"
            "场地在 x、y、z 三轴可调，方块支持 24 种朝向；水、岩浆、酸、燃料按定体积份数"
            "流动并相互反应，重力方块塌落、易燃物蔓延、炸药连锁爆炸、结构方块可记忆重建。"
            "系统采用逻辑层与表现层分离的架构，纯 C# 逻辑可完成 383 项自检，"
            "并已构建 Windows、Android 与 WebGL 三端产物。")

# 图插在哪一段之后：(锚点文字, 文件名, 图注)
# (锚点文字, 文件名, 图注, 宽度cm)；竖屏图比横屏窄一半，不然会顶满整页
FIGURES = [
    ("这正是这个游戏的核心动作", "01_主菜单.png", "图1  层落的主菜单", 12.5),
    ("就能像看剖面图一样判断深处的情况", "02_三维场地两层.png", "图2  三维场地与层俯视图（z = 2）", 12.5),
    ("把用不上的前后移动收起来", "11_手机竖屏_游玩.png", "图3  手机竖屏版式：分数条、场地与操作带", 6.4),
    ("中间留出更宽的场地", "13_手机横屏_游玩.png", "图4  手机横屏版式：左右两侧操作区", 12.5),
    ("的拾取逻辑和主场景的射线拾取是同一套代码", "06_创意工坊.png", "图5  创意工坊：5×5×5 建造盒与自定义模具", 12.5),
    ("这条设计目标在代码里的落点", "05_机制总览下.png", "图6  特殊方块机制总览（规则页）", 12.5),
    ("碎片飞到字标位置、各自变成字母，拼成 SUBSTRATA", "03_消行粒子.png", "图7  消行瞬间的碎块粒子", 12.5),
]


def strip_no(text):
    """标题样式自带多级编号（1.1 / 1.1.1），正文里别再手写一遍，否则目录会变成「1.1  1.1 设计目标」。"""
    return re.sub(r"^\d+(\.\d+)*\s*", "", text.strip())


def clear_runs(p, text):
    p.runs[0].text = text
    for r in p.runs[1:]:
        r.text = ""


def add_body(doc, text):
    """正文一段：Normal 样式（首行缩进 2 字），**粗体** 拆成 run。"""
    p = doc.add_paragraph(style="Normal")
    for i, seg in enumerate(re.split(r"\*\*", text)):
        if not seg:
            continue
        r = p.add_run(seg)
        if i % 2 == 1:
            r.bold = True
    return p


def add_caption(doc, text, anchor=None):
    p = doc.add_paragraph(style="Normal") if anchor is None else anchor.insert_paragraph_after()
    r = p.add_run(text)
    r.font.size = Pt(9)
    r.bold = True
    r.font.east_asia_name = "仿宋"
    r.font.name = "Times New Roman"
    p.alignment = WD_ALIGN_PARAGRAPH.CENTER
    p.paragraph_format.first_line_indent = Pt(0)
    return p


def add_figure(doc, anchor_text, path, caption, width_cm=12.5):
    anchor = None
    for p in doc.paragraphs:
        if anchor_text in p.text:
            anchor = p
    if anchor is None:
        print("  锚点未找到:", anchor_text)
        return
    pic = anchor.insert_paragraph_after()
    pic.alignment = WD_ALIGN_PARAGRAPH.CENTER
    pic.paragraph_format.first_line_indent = Pt(0)
    pic.paragraph_format.space_before = Pt(6)
    pic.add_run().add_picture(path, width=Cm(width_cm))
    add_caption(doc, caption, anchor=pic)


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    shutil.copyfile(TPL, OUT)
    doc = Document(OUT)

    # ---- 封面 ----
    ps = doc.paragraphs
    clear_runs(ps[0], TITLE_LINE1)
    clear_runs(ps[1], TITLE_LINE2)
    for p in ps:
        t = p.text.strip()
        if t.startswith("姓") and "名" in t:
            clear_runs(p, "姓              名：鲍文凯")
        elif "课" in t and "程" in t and "名" in t and "称" in t:
            clear_runs(p, "课    程   名   称：虚拟现实导论")
        elif "指" in t and "导" in t and "教" in t and "师" in t:
            clear_runs(p, "指   导   教   师：刘宇涵")
        elif t.startswith("2026年"):
            clear_runs(p, "2026年12月")
        elif t.startswith("（每个同学一份"):
            p.delete()

    # ---- 目录：清空占位条目，留一个标记给 Word 插自动目录 ----
    toc_head = None
    for p in doc.paragraphs:
        if p.text.strip() == "目录":
            toc_head = p
            break
    if toc_head is None:
        raise SystemExit("找不到目录标题")

    # 模板目录是静态文本（不是域），逐条删掉，位置留个标记给 Word 插自动目录。
    # 按文字前缀匹配，不按对象身份 —— tencent-docx 每次取 paragraph 都是新包装对象，`is` 比不出来。
    STATIC = ("三级项目名称", "1.1 设计目标", "1.2 设计方案", "1.2.1 故事梗概", "1.2.2 创作环境",
              "1.3 场景规划", "1.4 角色创造", "1.5 实现", "1.6 后期", "1.7 心得", "1.8 参考文献",
              "成绩构成")
    for p in list(doc.paragraphs):
        t = p.text.strip()
        if t and t.startswith(STATIC):
            p.delete()
    marker = toc_head.insert_paragraph_after()
    marker.add_run("<<TOC>>")

    # ---- 正文：删掉模板里的样例 ----
    i0 = None
    for i, p in enumerate(doc.paragraphs):
        if p.text.startswith("一、三级项目名称"):
            i0 = i
            break
    if i0 is None:
        raise SystemExit("找不到正文样例起点")
    for t in list(doc.tables):
        t.delete()
    tail = list(doc.paragraphs)[i0:]
    for p in tail[:-1]:
        p.delete()
    clear_runs(tail[-1], "")

    # ---- 正文标题 + 摘要 ----
    t = doc.add_paragraph(PROJECT, style="Heading 1")
    t.alignment = WD_ALIGN_PARAGRAPH.CENTER
    t.paragraph_format.first_line_indent = Pt(0)
    r = t.runs[0]
    r.font.size = Pt(18)
    r.bold = True
    r.font.east_asia_name = "仿宋"
    ab = doc.add_paragraph(style="CAbstract")
    ab.add_run(ABSTRACT)

    # ---- 正文（从 md 读，跳过一级标题行） ----
    lines = open(MD, encoding="utf-8").read().splitlines()
    bullets = 0
    for raw in lines:
        line = raw.rstrip()
        if not line.strip():
            bullets = 0
            continue
        if line.startswith("## "):
            doc.add_paragraph(line[3:].strip(), style="Heading 3")
            bullets = 0
        elif line.startswith("# "):
            doc.add_paragraph(line[2:].strip(), style="Heading 2")
            bullets = 0
        elif line.startswith("- "):
            bullets += 1
            add_body(doc, "（%d）%s" % (bullets, line[2:].strip()))
        elif line.startswith("[") and "] " in line:
            doc.add_paragraph(line.strip(), style="Reference")
            bullets = 0
        else:
            add_body(doc, line.strip())
            bullets = 0

    # ---- 插图 ----
    for anchor_text, name, cap, width in FIGURES:
        path = os.path.join(FIGS, name)
        if not os.path.exists(path):
            print("  缺图:", name)
            continue
        add_figure(doc, anchor_text, path, cap, width)

    doc.save()
    print("已生成:", OUT)


if __name__ == "__main__":
    main()
