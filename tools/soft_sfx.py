"""Original Substrata effects. Requires numpy and soundfile. All times in seconds."""
from pathlib import Path
import zlib
import numpy as np
import soundfile as sf

SR = 44100
OUT = Path(__file__).resolve().parents[1] / 'Assets/Resources/Sfx'


def render(name):
    rng = np.random.default_rng(zlib.crc32(name.encode()))
    t = np.arange(int(1.35 * SR)) / SR

    def env(start, decay, rise=.006):
        u = np.maximum(t-start, 0)
        return (1-np.exp(-u/rise))**2 * np.exp(-u/decay)

    def noise(lo, hi):
        f = np.fft.rfftfreq(len(t), 1/SR)
        band = (1-np.exp(-(f/lo)**4)) * np.exp(-(f/hi)**4)
        y = np.fft.irfft(np.fft.rfft(rng.normal(size=len(t)))*band, n=len(t))
        return y/y.std()

    def sine(hz, start=0):
        return np.sin(2*np.pi*hz*(t-start))

    if name in ('levelup', 'pickup_xp'):
        # Muted mallets. A rising fifth for one row, a longer add-nine chord for a combo.
        notes = [293.66, 440, 587.33, 659.25] if name=='levelup' else [293.66, 440]
        x = np.zeros_like(t)
        for i, hz in enumerate(notes):
            start = .087*i
            x += (sine(hz,start)+.21*sine(hz*2.003,start)+.055*sine(hz*3,start))*env(start,.183,.005)*.91**i
            x += .15*noise(380,1400)*env(start,.014,.002)
        length, peak = .72+start, .32
    elif 'explode' in name:
        # A downward kick, air displacement, then filtered reflections and loose rubble.
        base = rng.uniform(66,90)
        cycles = base*t+5.5*(1-np.exp(-t/.042))
        x = (np.sin(2*np.pi*cycles)+.35*np.sin(4*np.pi*cycles))*env(0,.15,.003)
        x += .82*noise(65,410)*env(0,.173,.002)+.33*noise(400,1900)*env(0,.036,.0018)
        x += .36*noise(80,255)*env(.085,.263,.029)
        for at in rng.uniform(.07,.39,9):
            x += .13*noise(380,1600)*env(at,.021,.002)
        length, peak = 1.19, .59
    elif name=='break_glass':
        x = .58*noise(480,2860)*env(0,.029,.002)+.55*sine(480)*env(0,.041,.002)
        for i, hz in enumerate([1180,1560,910,1850,1280,740,1380,1030,840]):
            at = .004 + .006*i*i + rng.uniform(0,.011)
            x += (.47*sine(hz,at)+.11*sine(hz*1.53,at)+.12*noise(700,3000))*env(at,.052,.002)*.84**i
        length, peak = .68, .32
    elif name in ('fuse','tnt_fuse','fizz'):
        steam = name=='fizz'
        x = noise(350,2450) * (.78+.18*np.sin(37*t)+.09*np.sin(61*t))
        x *= env(0,.145,.008) if steam else env(0,1.35,.05)
        for at in rng.uniform(.018,.34 if steam else .86,15):
            x += .33*sine(rng.uniform(600,1440),at)*env(at,.016,.002)
        length, peak = (.59,.27) if steam else (.98,.235)
    else:
        breaking = name.startswith('break')
        hz = {'break_wood':245, 'break_sand':125, 'break_gravel':190,
              'break_stone':155,'click':520}.get(name,rng.uniform(285,336))
        x = (.69*sine(hz)+.22*sine(1.72*hz))*env(0,.022,.002)
        x += noise(280,1850)*env(0,.014,.0016)*.39
        if breaking:
            for at in rng.uniform(.01,.135,9):
                x += .25*noise(hz,7*hz)*env(at,.024,.002)
        length, peak = (.29,.37) if breaking else (.117,.255)

    x = x[:round(length*SR)]
    tail = min(len(x)//4,round(.068*SR))
    x[-tail:] *= np.cos(np.linspace(0,np.pi/2,tail))**2
    x = np.tanh(x/(np.max(np.abs(x))*.81))
    return x * (peak/np.max(np.abs(x)))


def build(ui_only=False):
    names = ['break_'+s for s in ('glass','gravel','wood','sand','stone')]
    names += ['click','place_stone','explode','fizz','fuse','tnt_fuse','levelup','pickup_xp']
    names += ['tnt_explode'+str(i) for i in range(1,5)]
    if not ui_only:
        names += ['Place/tap'+str(i) for i in range(1,5)]
    for name in names:
        path = OUT / (name+'.ogg')
        path.parent.mkdir(parents=True,exist_ok=True)
        sf.write(path,render(path.stem),SR,subtype='VORBIS')
        data, rate = sf.read(path)
        assert rate==SR and np.isfinite(data).all() and np.max(np.abs(data))<.74, name
    print('Validated',len(names),'effects')
