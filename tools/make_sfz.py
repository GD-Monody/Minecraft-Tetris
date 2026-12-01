"""给一堆采样 wav 生成 SFZ 映射（VSCO 2 CE 只发 wav，不带 SFZ）。

VSCO 的采样是稀疏的：小提琴合奏只有 A2 / B2 / D3 / F#3 / G2 / A3 / C4 / E4 / G4 / B4 / D5 这些点，
靠 SFZ 的 pitch_keycenter 让 sfizz 自动移调填补中间的音。所以这里按音高排序，
每个采样负责「到下一个采样的一半」那段键域。

文件名里的信息用正则抓：
    VlnEns_susVib_A2_v1.wav        -> 音名 A2，力度层 1
    susvib_A2_v1_1.wav             -> 音名 A2，力度层 1
    ..._F#3_v2.wav                 -> 音名 F#3

用法：
    py -3 tools/make_sfz.py <采样目录> <输出.sfz> [--name 显示名]
"""

import os
import re
import sys

NOTE_BASE = {"C": 0, "D": 2, "E": 4, "F": 5, "G": 7, "A": 9, "B": 11}
# 音名 -> MIDI：C4 = 60（科学音高，A4 = 69）
NOTE_RE = re.compile(r"([A-G])([#b]?)(-?\d+)")


def parse_note(name):
    """从文件名里抓最后一个音名，返回 (midi, vel_layer)。"""
    stem = os.path.splitext(name)[0]
    matches = list(NOTE_RE.finditer(stem))
    if not matches:
        return None, None

    m = matches[-1]
    letter, accidental, octave = m.group(1), m.group(2), int(m.group(3))
    midi = NOTE_BASE[letter] + (1 if accidental == "#" else -1 if accidental == "b" else 0)
    midi += (octave + 1) * 12

    # 力度层：v1 / v2 / v3（有些文件还带 _1 后缀）
    vmatch = re.search(r"[_v](\d+)", stem[m.end():])
    layer = int(vmatch.group(1)) if vmatch else 1
    return midi, layer


def build(sample_dir, out_sfz, display_name):
    files = sorted(f for f in os.listdir(sample_dir) if f.lower().endswith(".wav"))
    entries = []
    for f in files:
        midi, layer = parse_note(f)
        if midi is None:
            continue
        entries.append((midi, layer, os.path.join(sample_dir, f)))

    if not entries:
        sys.exit("这个目录里没认出任何音名，检查文件名格式")

    entries.sort(key=lambda e: (e[1], e[0]))

    layers = sorted(set(e[1] for e in entries))
    layer_index = {v: i for i, v in enumerate(layers)}
    n = max(len(layers), 1)
    # 每层的力度区间：128 均分
    step = 127 // n

    # 不要写 <control> default_path：sfizz 会把 default_path 和 sample 直接拼起来
    # （少一个斜杠就变成 ".susvib_C1.wav" 这种，整库 region 全被判为失效）。
    # SFZ 默认就以 sfz 文件所在目录为基准，够用。
    lines = [
        "// 由 tools/make_sfz.py 生成，采样来自 VSCO 2 CE（CC0）",
        "",
    ]

    for layer in layers:
        subset = [e for e in entries if e[1] == layer]
        lo_vel = 1 + layer_index[layer] * step
        hi_vel = 127 if layer == layers[-1] else lo_vel + step - 1
        lines.append(f"<group> lovel={lo_vel} hivel={hi_vel}")

        for i, (midi, _layer, path) in enumerate(subset):
            # 负责范围：往两边各摊一半，两端外扩一点
            prev_midi = subset[i - 1][0] if i > 0 else midi - 2
            next_midi = subset[i + 1][0] if i + 1 < len(subset) else midi + 2
            lo = midi - (midi - prev_midi) // 2
            hi = midi + (next_midi - midi) // 2
            lo = max(0, min(127, lo))
            hi = max(0, min(127, hi))
            # 相对路径以 **sfz 文件所在目录** 为基准（SFZ 的默认解析基准），
            # 不是采样目录 —— 采样在子目录里时必须带上那一段。
            rel = os.path.relpath(path, os.path.dirname(os.path.abspath(out_sfz))).replace("\\", "/")
            lines.append(f"<region> sample={rel} key={lo}-{hi} pitch_keycenter={midi}")

        lines.append("")

    os.makedirs(os.path.dirname(os.path.abspath(out_sfz)), exist_ok=True)
    with open(out_sfz, "w", encoding="utf-8") as f:
        f.write("\n".join(lines))

    print(f"{os.path.basename(out_sfz)}: {len(entries)} 个 region，"
          f"{len(layers)} 个力度层，音域 {min(e[0] for e in entries)}~{max(e[0] for e in entries)}（MIDI）")


def main():
    if len(sys.argv) < 3:
        sys.exit("用法: py -3 tools/make_sfz.py <采样目录> <输出.sfz>")

    sample_dir, out_sfz = sys.argv[1], sys.argv[2]
    name = os.path.splitext(os.path.basename(out_sfz))[0]
    build(sample_dir, out_sfz, name)


if __name__ == "__main__":
    main()
