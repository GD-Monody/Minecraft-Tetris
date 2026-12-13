"""按官方模板重排《虚拟现实导论》结课报告。

模板是「四道题 + 空白答题区」的版式，所以不重写题目：
保留模板里的四道题（带分值、带自动编号），把空白答题区删掉，
在每道题下面按模板的正文格式（仿宋 12pt、首行缩进 2 字、1.5 倍行距）写答案。
"""

import os
import shutil

from tencent_docx import Document
from tencent_docx.shared import Pt
from tencent_docx.enum.text import WD_ALIGN_PARAGRAPH

ROOT = r"D:\DeepSeek-Harness\MinecraftTetris"
TPL = os.path.join(ROOT, "交付材料", "模板", "虚拟现实导论-结课报告-模版2026.docx")
OUT_DIR = os.path.join(ROOT, "交付材料", "重建")
OUT = os.path.join(OUT_DIR, "202511040287+鲍文凯+计算机25-6+结课报告.docx")
MD = os.path.join(ROOT, "交付材料", "报告正文-结课.md")


def clear_runs(p, text):
    p.runs[0].text = text
    for r in p.runs[1:]:
        r.text = ""


def style_body(p, indent_pt=24):
    for r in p.runs:
        r.font.name = "Times New Roman"
        r.font.east_asia_name = "仿宋"
        r.font.size = Pt(12)
    p.alignment = WD_ALIGN_PARAGRAPH.JUSTIFY
    p.paragraph_format.first_line_indent = Pt(indent_pt)
    p.paragraph_format.line_spacing = 1.5
    return p


def style_head(p):
    for r in p.runs:
        r.font.name = "Times New Roman"
        r.font.east_asia_name = "黑体"
        r.font.size = Pt(12)
        r.bold = True
    p.alignment = WD_ALIGN_PARAGRAPH.LEFT
    p.paragraph_format.first_line_indent = Pt(0)
    p.paragraph_format.space_before = Pt(9)
    p.paragraph_format.line_spacing = 1.5
    return p


def parse_md(path):
    """返回 [(小标题, [段落...]), ...]，按 md 里的 # 切分。"""
    blocks = []
    for raw in open(path, encoding="utf-8").read().splitlines():
        line = raw.strip()
        if not line:
            continue
        if line.startswith("## "):
            blocks.append((line[3:].strip(), []))
        elif line.startswith("# "):
            blocks.append((line[2:].strip(), []))
        elif blocks:
            blocks[-1][1].append(line)
        else:
            blocks.append((None, [line]))
    return blocks


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    shutil.copyfile(TPL, OUT)
    doc = Document(OUT)

    # 封面
    for p in doc.paragraphs:
        t = p.text
        if t.startswith("姓") and "名" in t:
            clear_runs(p, "姓    名：鲍文凯")
        elif t.startswith("学") and "号" in t:
            clear_runs(p, "学    号：202511040287")
        elif t.startswith("班") and "级" in t:
            clear_runs(p, "班    级：计算机25-6")
        elif t.startswith("专") and "业" in t:
            clear_runs(p, "专    业：计算机科学与技术")
        elif t.startswith("指导教师"):
            clear_runs(p, "指导教师：刘宇涵")
        elif t.strip().startswith("2026年"):
            clear_runs(p, "2026年12月12日")

    # 删掉模板里给学生看的说明行
    for p in list(doc.paragraphs):
        if p.text.strip().startswith("请围绕以下四个主题"):
            p.delete()

    # 四道题：按「（6分）」「（2分）」认
    questions = [p for p in doc.paragraphs if "分）" in p.text and ("（" in p.text)]
    if len(questions) != 4:
        print("题目数量异常:", len(questions))

    blocks = parse_md(MD)
    print("md 段数:", len(blocks))

    # 删掉空白答题区：题目之间/之后的空段（保留最后一个带节属性的段落）
    qset = set()
    for q in questions:
        qset.add(q.text.strip())
    for p in list(doc.paragraphs):
        if p.text.strip() or p is doc.paragraphs[-1]:
            continue
        if p.style and p.style.name == "Normal":
            try:
                p.delete()
            except Exception:
                pass

    # 逐题插答案
    for q, (head, paras) in zip(questions, blocks):
        anchor = q
        if head:
            hp = anchor.insert_paragraph_after()
            hp.add_run(head)
            style_head(hp)
            anchor = hp
        for text in paras:
            bp = anchor.insert_paragraph_after()
            import re
            for i, seg in enumerate(re.split(r"\*\*", text)):
                if not seg:
                    continue
                r = bp.add_run(seg)
                if i % 2 == 1:
                    r.bold = True
            style_body(bp)
            anchor = bp

    doc.save()
    print("已生成:", OUT)


if __name__ == "__main__":
    main()
