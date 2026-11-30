"""单行消除音（pickup_xp）的几个候选，做成试听页。

背景：升级音（消 2 行以上）是 C#5 F#5 A#5 C#6 的钢琴琶音，用户觉得好听、保留。
但只消一行时播的是另一条 C#6/F#6/A#6 ——比升级音还高一个八度，消一行反而更扎耳。

所以这里试的方向都是「升级音的缩写」：同一套黑键、同一个上行手势，更短更轻。

    now  旧版（C#6 起，作对照）
    a    三个音 C#5 F#5 A#5（升级音去掉最后一个高音）
    b    两个音 C#5 A#5（跳进，最短促）
    lv   升级音本身，放在最上面做参照 —— 单行音要能跟它接得上

用法：
    py -3 tools/pickup_variants.py
产物：
    Logs/sfx_pickup/*.wav + index.html
"""
import os
import sys
import wave

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import build_sfx as bs

SR = bs.SR
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "Logs", "sfx_pickup")


def v_levelup():
    n = bs.secs(0.60)
    return bs.ui_levelup(n, bs.seed_of("levelup"))


def v_now():
    """旧版单行：C#6 F#6 A#6，三个音挤在 100ms 里。"""
    n = bs.secs(0.50)
    notes = ["C#6", "F#6", "A#6"]
    delays = (0.0, 0.052, 0.100)
    x = np.zeros(n)
    for i, (name, dl) in enumerate(zip(notes, delays)):
        off = int(SR * dl)
        seg = min(int(SR * 0.38), n - off)
        if seg <= 0:
            continue
        d = bs.pn(bs.BK[name], seg / SR, 0.22 - i * 0.03, bs.seed_of("pickup_xp") + i * 17,
                  0.46, brightness=1.15)
        d = d[:seg]
        x[off:off + d.shape[0]] += d * (0.9 - i * 0.1)
    return bs.norm(x, 0.5)


def v_a():
    """三个音：升级音去掉最后那个高音，间隔更短、尾巴更干。"""
    n = bs.secs(0.44)
    notes = ["C#5", "F#5", "A#5"]
    x = np.zeros(n)
    step = int(SR * 0.058)
    for i, name in enumerate(notes):
        off = i * step
        seg = min(int(SR * 0.34), n - off)
        if seg <= 0:
            break
        d = bs.pn(bs.BK[name], seg / SR, 0.18, bs.seed_of("pickup_xp") + i * 17,
                  0.40, brightness=0.95)
        d = d[:seg]
        x[off:off + d.shape[0]] += d * (0.92 - i * 0.09)
    return bs.norm(bs.lowpass(x, 5600), 0.46)


def v_b():
    """两个音：C#5 跳到 A#5，只有一下「叮—咚」，最不占位置。"""
    n = bs.secs(0.40)
    notes = ["C#5", "A#5"]
    x = np.zeros(n)
    for i, name in enumerate(notes):
        off = int(SR * 0.075 * i)
        seg = min(int(SR * 0.32), n - off)
        if seg <= 0:
            break
        d = bs.pn(bs.BK[name], seg / SR, 0.16, bs.seed_of("pickup_xp") + i * 23,
                  0.42, brightness=0.95)
        d = d[:seg]
        x[off:off + d.shape[0]] += d * (0.95 - i * 0.12)
    return bs.norm(bs.lowpass(x, 5600), 0.46)


VARIANTS = [
    ("lv", "升级音（消 2 行以上，参照）", v_levelup),
    ("now", "旧版单行（C#6 起，现在嫌尖的这个）", v_now),
    ("a", "A：三个音 C#5 F#5 A#5（推荐）", v_a),
    ("b", "B：两个音 C#5 A#5", v_b),
]


def write_wav(path, x):
    st = np.stack([x * 0.99, x * 0.99], axis=1)
    pcm = (np.clip(st, -1, 1) * 32767).astype("<i2")
    with wave.open(path, "wb") as w:
        w.setnchannels(2)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())


def main():
    os.makedirs(OUT, exist_ok=True)
    for f in os.listdir(OUT):
        os.remove(os.path.join(OUT, f))

    for key, _, fn in VARIANTS:
        write_wav(os.path.join(OUT, key + ".wav"), fn())

    rows = "".join(
        '<div class="grp"><div class="t">%s</div>'
        '<button class="snd" onclick="p(\'%s.wav\',this)">试听</button></div>' % (label, key)
        for key, label, _ in VARIANTS)

    page = """<!DOCTYPE html><html lang="zh-CN"><head><meta charset="utf-8">
<title>单行消除音候选</title><style>
body{background:#141821;color:#dde3ee;font:14px/1.6 system-ui,"Noto Sans SC","Microsoft YaHei",sans-serif;margin:0;padding:28px}
h1{font-size:20px;margin:0 0 6px}p.sub{color:#8592a8;margin:0 0 22px;font-size:13px}
.grp{display:flex;align-items:center;gap:16px;border-bottom:1px solid #232b3a;padding:12px 0}
.t{width:340px;color:#8fd6a8;font-size:13px}
.snd{background:#1e2532;color:#cfd8e8;border:1px solid #2e3a4e;border-radius:8px;padding:9px 20px;
font-size:13px;cursor:pointer;font-family:inherit}
.snd:hover{background:#27324a}.snd.on{background:#2f4a3a;border-color:#4f8a68;color:#b8f0cf}
</style></head><body><h1>单行消除音</h1>
<p class="sub">先听最上面的升级音，再听下面的单行候选 —— 理想效果是「同一句话说得轻一点」。</p>
%s
<script>function p(f,b){document.querySelectorAll('.snd').forEach(x=>x.classList.remove('on'));
b.classList.add('on');var a=new Audio(f);a.volume=1;a.play();a.onended=()=>b.classList.remove('on');}</script>
</body></html>""" % rows

    open(os.path.join(OUT, "index.html"), "w", encoding="utf-8").write(page)
    print("已生成", OUT)


if __name__ == "__main__":
    main()
