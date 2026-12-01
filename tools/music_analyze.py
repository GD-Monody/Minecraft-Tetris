"""看一眼每首 BGM 的“体质”，用来照着做新曲。

只听三条就够判断“电子感”强弱：
  · 谱质心（centroid）：整体亮度。越高越“电子/明亮”，越低越“闷/暖”。
  · 低频占比：<150Hz 的能量比例。高的多半有厚贝斯或鼓。
  · 击打密度：能量包络里突变点的密度，近似“鼓/拨弦有多密”。

外加一个粗糙的 BPM 估计（onset 包络自相关），给新曲定速度参考。

用法：py -3 tools/music_analyze.py [目录]
"""

import glob
import os
import sys

import numpy as np
import soundfile as sf

SR_TARGET = 22050


def load(path):
    data, sr = sf.read(path, dtype="float32", always_2d=True)
    mono = data.mean(axis=1)
    if sr != SR_TARGET:
        # 简单线性重采样够用了，这里只是做统计
        n = int(len(mono) * SR_TARGET / sr)
        idx = np.linspace(0, len(mono) - 1, n)
        mono = np.interp(idx, np.arange(len(mono)), mono)
    return mono, SR_TARGET


def spectral_centroid(x, sr, win=2048, hop=1024):
    if len(x) < win:
        return 0.0
    frames = 1 + (len(x) - win) // hop
    window = np.hanning(win)
    freqs = np.fft.rfftfreq(win, 1 / sr)
    acc = 0.0
    tot = 0.0
    for i in range(0, frames, 4):     # 每 4 帧取一帧，够统计了
        seg = x[i * hop:i * hop + win] * window
        mag = np.abs(np.fft.rfft(seg))
        s = mag.sum()
        if s > 1e-9:
            acc += float((mag * freqs).sum() / s) * s
            tot += s
    return acc / tot if tot > 0 else 0.0


def low_ratio(x, sr, cutoff=150.0):
    if len(x) < 4096:
        return 0.0
    spec = np.abs(np.fft.rfft(x[: min(len(x), sr * 30)]))
    freqs = np.fft.rfftfreq(min(len(x), sr * 30), 1 / sr)
    total = spec.sum()
    if total <= 0:
        return 0.0
    return float(spec[freqs < cutoff].sum() / total)


def onset_env(x, sr, hop=512, win=1024):
    frames = 1 + (len(x) - win) // hop
    prev = None
    env = np.zeros(max(frames, 0))
    window = np.hanning(win)
    for i in range(frames):
        seg = x[i * hop:i * hop + win] * window
        mag = np.abs(np.fft.rfft(seg))
        if prev is not None:
            env[i] = np.maximum(mag - prev, 0).sum()
        prev = mag
    return env


def estimate_bpm(x, sr):
    env = onset_env(x, sr)
    if len(env) < 64:
        return 0.0
    env = env - env.mean()
    ac = np.correlate(env, env, mode="full")[len(env) - 1:]
    lo = int(60 / 180 * sr / 512)     # 180 BPM 上限
    hi = int(60 / 60 * sr / 512)      # 60 BPM 下限
    if hi <= lo or hi >= len(ac):
        return 0.0
    lag = lo + int(np.argmax(ac[lo:hi]))
    return 60.0 * sr / 512 / lag if lag else 0.0


def hit_density(x, sr):
    env = onset_env(x, sr)
    if len(env) < 8:
        return 0.0
    thr = env.mean() + env.std()
    peaks = int((env > thr).sum())
    return peaks / (len(env) * 512 / sr)     # 每秒突变点


def main():
    root = sys.argv[1] if len(sys.argv) > 1 else os.path.join(
        os.path.dirname(os.path.dirname(os.path.abspath(__file__))),
        "Assets", "Resources", "Music")

    print(f"{'曲目':<18}{'时长':>6}{'BPM':>7}{'质心Hz':>9}{'低频%':>8}{'击打/s':>8}")
    for path in sorted(glob.glob(os.path.join(root, "*.ogg"))):
        name = os.path.basename(path).replace(".ogg", "")
        try:
            x, sr = load(path)
        except Exception as e:
            print(name, "读取失败", e)
            continue
        print(f"{name:<18}{len(x)/sr:>6.0f}{estimate_bpm(x, sr):>7.0f}"
              f"{spectral_centroid(x, sr):>9.0f}{low_ratio(x, sr)*100:>8.0f}"
              f"{hit_density(x, sr):>8.1f}")


if __name__ == "__main__":
    main()
