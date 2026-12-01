"""把采样音源渲染出来的 WAV 拉到和 numpy 版一致的响度。

为什么需要：FluidSynth / sfizz 出来的音量完全看音源本身的录制电平，Salamander 这类
高动态钢琴库渲染出来 RMS 只有 -50dB，直接听就是“几乎没声”。numpy 版则由引擎统一
归一到 -14.5 dBFS，两者摆在一起 A/B 根本没法比。

这里统一做到 RMS -14.5 dB、峰值不超过 -0.5 dBFS（超了就用峰值压）。

用法：py -3 tools/music_normalize.py 输入.wav [输出.wav]
"""

import sys

import numpy as np
import soundfile as sf

TARGET_RMS_DB = -14.5
PEAK_LIMIT = 0.944          # ≈ -0.5 dBFS


def main():
    if len(sys.argv) < 2:
        sys.exit("用法: py -3 tools/music_normalize.py 输入.wav [输出.wav]")

    src = sys.argv[1]
    dst = sys.argv[2] if len(sys.argv) > 2 else src.replace(".wav", "_norm.wav")

    data, sr = sf.read(src, dtype="float32", always_2d=True)
    mono = data.mean(axis=1)
    rms = float(np.sqrt((mono ** 2).mean()))
    if rms <= 1e-9:
        sys.exit("这段音频是静音的，先检查渲染有没有出错")

    gain = 10 ** (TARGET_RMS_DB / 20.0) / rms
    out = data * gain

    peak = float(np.abs(out).max())
    if peak > PEAK_LIMIT:
        out *= PEAK_LIMIT / peak

    sf.write(dst, out, sr, subtype="PCM_16")
    print("%s -> %s  gain %+.1f dB，峰值 %.2f" % (src.split("/")[-1], dst.split("/")[-1],
                                                 20 * np.log10(gain), float(np.abs(out).max())))


if __name__ == "__main__":
    main()
