"""Backstab on a skeleton: blade grinding through the spine, ribs cracking, a heavy critical thud,
fragments clattering down, long dungeon tail."""
import os, sys
import numpy as np
from scipy import signal
from scipy.io import wavfile

SR = 44100
OUT = sys.argv[1]
rng = np.random.default_rng(77)


def t_axis(d): return np.arange(int(d * SR)) / SR
def noise(d): return rng.standard_normal(int(d * SR))
def bp(x, lo, hi, o=2): return signal.sosfilt(signal.butter(o, [lo, hi], btype='band', fs=SR, output='sos'), x)
def lp(x, f, o=2): return signal.sosfilt(signal.butter(o, f, btype='low', fs=SR, output='sos'), x)
def hp(x, f, o=2): return signal.sosfilt(signal.butter(o, f, btype='high', fs=SR, output='sos'), x)
def pad_to(x, n): return np.pad(x, (0, max(0, n - len(x))))[:n]
def mix(*p):
    n = max(len(x) for x in p)
    return sum(pad_to(x, n) for x in p)
def at(x, d): return np.pad(x, (int(d * SR), 0))


def reverb(x, wet, length, tau, tone):
    ir = lp(noise(length), tone) * np.exp(-t_axis(length) / tau)
    ir /= np.sqrt(np.sum(ir ** 2))
    y = signal.fftconvolve(x, ir)[: len(x) + int(length * SR * 0.6)]
    return pad_to(x, len(y)) * (1 - wet) + y * wet


def save(name, x, peak=0.92):
    fade = int(0.02 * SR)
    x = x.copy(); x[-fade:] *= np.linspace(1, 0, fade)
    x = x / np.max(np.abs(x)) * peak
    wavfile.write(os.path.join(OUT, name + '.wav'), SR, (x * 32767).astype(np.int16))


def knock(f0, decay, dur=0.3, ratios=(1.0, 2.32, 4.25, 6.7), amps=(1.0, 0.55, 0.3, 0.15)):
    t = t_axis(dur)
    x = sum(a * np.sin(2 * np.pi * f0 * r * t + rng.uniform(0, 6)) * np.exp(-t / (decay / (1 + 0.5 * k)))
            for k, (r, a) in enumerate(zip(ratios, amps)))
    exc = hp(noise(0.004), 1500) * np.hanning(int(0.004 * SR))
    return mix(x, exc * 0.8)


def click(amp):
    return hp(noise(0.003), 3000) * np.exp(-t_axis(0.003) / 0.0007) * amp


def scrape(dur, f_lo, f_hi):
    """Steel grinding along bone: metallic resonances excited by gritty, stuttering friction."""
    t = t_axis(dur)
    grit = noise(dur) * (0.4 + 0.6 * (rng.random(len(t)) < 0.02).astype(float))   # stick-slip bursts
    grit = lp(np.convolve(grit, np.ones(30) / 30, 'same'), 6000) + noise(dur) * 0.15
    ring = sum(bp(grit, f * 0.985, f * 1.015) * a
               for f, a in [(f_lo, 1.0), (f_lo * 1.62, 0.7), (f_lo * 2.71, 0.5), (f_hi, 0.4)])
    env = np.minimum(t / 0.01, 1) * np.exp(-t / (dur * 0.35))
    return ring * env


def build(seed_shift, base):
    parts = []
    # 1) blade bites in: short bright "shk" + metallic scrape as it slides between vertebrae
    parts.append(hp(noise(0.02), 2000) * np.exp(-t_axis(0.02) / 0.004) * 1.4)
    parts.append(scrape(0.32, 2300 + seed_shift * 180, 7200) * 1.1)

    # 2) the spine gives way: a fast chain of big cracks, low and hollow (big bones)
    crunch_t = 0.0
    for k in range(7):
        crunch_t += rng.uniform(0.006, 0.02)
        f0 = base * rng.uniform(0.75, 1.3)
        parts.append(at(knock(f0, rng.uniform(0.035, 0.06)) * (1.0 - 0.09 * k), crunch_t))
        for _ in range(4):
            parts.append(at(click(rng.uniform(0.4, 1.2)), crunch_t + rng.uniform(0, 0.012)))

    # 3) ribs snapping a moment later, higher and drier
    for k in range(5):
        parts.append(at(knock(rng.uniform(900, 1400), 0.02, 0.12) * 0.55, 0.09 + 0.025 * k + rng.uniform(0, 0.01)))

    # 4) critical weight: deep thud + sub drop
    t = t_axis(0.9)
    sub = np.sin(2 * np.pi * np.cumsum(70 * (32 / 70) ** (t / 0.9)) / SR) * np.exp(-t / 0.28)
    thud = lp(noise(0.25), 400) * np.exp(-t_axis(0.25) / 0.05)
    parts.append(sub * 2.2)
    parts.append(thud * 1.4)

    # 5) fragments clattering down onto stone over the next half second
    for k in range(26):
        d = 0.12 + 0.6 * rng.random() ** 1.5
        f = rng.uniform(1300, 3400)
        parts.append(at(knock(f, rng.uniform(0.005, 0.012), 0.05) * rng.uniform(0.15, 0.5) * (1 - d), d))

    x = mix(*parts)
    x = np.tanh(x / np.max(np.abs(x)) * 1.8)  # a little saturation so the crunch feels dense
    return reverb(x, 0.28, 2.0, 0.55, 3500)


save('backstab_bone_1', build(0, 380))
save('backstab_bone_2', build(1, 330))
print('ok')
