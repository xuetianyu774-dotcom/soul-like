"""Hit sounds by material: bone (skeletons), flesh, metal armour."""
import os, sys
import numpy as np
from scipy import signal
from scipy.io import wavfile

SR = 44100
OUT = sys.argv[1]
rng = np.random.default_rng(11)


def t_axis(d): return np.arange(int(d * SR)) / SR
def noise(d): return rng.standard_normal(int(d * SR))
def bp(x, lo, hi): return signal.sosfilt(signal.butter(2, [lo, hi], btype='band', fs=SR, output='sos'), x)
def lp(x, f): return signal.sosfilt(signal.butter(2, f, btype='low', fs=SR, output='sos'), x)
def hp(x, f): return signal.sosfilt(signal.butter(2, f, btype='high', fs=SR, output='sos'), x)
def pad_to(x, n): return np.pad(x, (0, max(0, n - len(x))))[:n]
def mix(*p):
    n = max(len(x) for x in p)
    return sum(pad_to(x, n) for x in p)
def at(x, d): return np.pad(x, (int(d * SR), 0))


def reverb(x, wet=0.15, length=0.7, tau=0.18, tone=4000):
    ir = lp(noise(length), tone) * np.exp(-t_axis(length) / tau)
    ir /= np.sqrt(np.sum(ir ** 2))
    y = signal.fftconvolve(x, ir)[: len(x) + int(length * SR * 0.5)]
    return pad_to(x, len(y)) * (1 - wet) + y * wet


def save(name, x, peak=0.9):
    fade = int(0.01 * SR)
    x = x.copy(); x[-fade:] *= np.linspace(1, 0, fade)
    x = x / np.max(np.abs(x)) * peak
    wavfile.write(os.path.join(OUT, name + '.wav'), SR, (x * 32767).astype(np.int16))


def knock(f0, decay, dur=0.25, ratios=(1.0, 2.32, 4.25, 6.7), amps=(1.0, 0.55, 0.3, 0.15)):
    """Hollow bone / wood knock: a few inharmonic modes with fast decay."""
    t = t_axis(dur)
    x = sum(a * np.sin(2 * np.pi * f0 * r * t + rng.uniform(0, 6)) * np.exp(-t / (decay / (1 + 0.5 * k)))
            for k, (r, a) in enumerate(zip(ratios, amps)))
    exc = hp(noise(0.004), 1500) * np.hanning(int(0.004 * SR))
    return mix(x, exc * 0.8)


def crack(dur=0.03, n_clicks=5):
    """Splintering: a hard transient plus a few micro-clicks."""
    parts = [hp(noise(0.006), 2500) * np.exp(-t_axis(0.006) / 0.0015) * 1.5]
    for _ in range(n_clicks):
        c = hp(noise(0.003), 3000) * np.exp(-t_axis(0.003) / 0.0007)
        parts.append(at(c * rng.uniform(0.3, 0.9), rng.uniform(0.001, dur)))
    return mix(*parts)


def rattle(count, start, spread, f_lo=1400, f_hi=3200, amp=0.35):
    """Loose bone fragments clattering after the hit."""
    parts = []
    for k in range(count):
        d = start + spread * (rng.random() ** 1.6)
        parts.append(at(knock(rng.uniform(f_lo, f_hi), rng.uniform(0.006, 0.014), 0.06) * amp * rng.uniform(0.4, 1.0)
                        * (1 - 0.5 * k / max(1, count)), d))
    return mix(*parts)


def blade(dur=0.09):
    """The blade slicing past: a thin metallic hiss."""
    n = bp(noise(dur), 4500, 9000)
    return n * np.hanning(len(n)) ** 2


# ---------- bone (skeletons) ----------
for i in range(4):
    f0 = rng.uniform(650, 950)
    x = mix(knock(f0, 0.045), crack(), at(knock(f0 * 1.35, 0.03), 0.004) * 0.5,
            rattle(6, 0.04, 0.22), blade() * 0.25,
            np.sin(2 * np.pi * 140 * t_axis(0.06)) * np.exp(-t_axis(0.06) / 0.015) * 0.35)
    save(f'hit_bone_{i + 1}', reverb(x, 0.12))
for i in range(2):
    f0 = rng.uniform(480, 620)
    x = mix(knock(f0, 0.07), crack(0.05, 9) * 1.3, at(knock(f0 * 1.5, 0.05), 0.012) * 0.8,
            at(knock(f0 * 0.8, 0.06), 0.03) * 0.6,
            rattle(14, 0.05, 0.45, amp=0.45), blade(0.12) * 0.3,
            np.sin(2 * np.pi * 95 * t_axis(0.12)) * np.exp(-t_axis(0.12) / 0.03) * 0.6)
    save(f'hit_bone_heavy_{i + 1}', reverb(x, 0.15))

# ---------- flesh (future human / beast enemies) ----------
def flesh(heavy):
    d = 0.35 if heavy else 0.22
    t = t_axis(d)
    thud = np.sin(2 * np.pi * np.cumsum(np.linspace(110 if heavy else 140, 45, len(t))) / SR) * np.exp(-t / (0.07 if heavy else 0.045))
    body = lp(noise(d), 900) * np.exp(-t / (0.06 if heavy else 0.035))
    squelch = bp(noise(d), 300, 1400) * np.exp(-t / 0.05) * (1 + 0.7 * np.sin(2 * np.pi * 31 * t))
    return mix(thud * 1.3, body * 0.8, at(squelch, 0.01) * 0.6, blade() * 0.3)

for i in range(3):
    save(f'hit_flesh_{i + 1}', reverb(flesh(False), 0.12))
for i in range(2):
    save(f'hit_flesh_heavy_{i + 1}', reverb(flesh(True), 0.15))

# ---------- metal armour ----------
for i in range(2):
    t = t_axis(0.5)
    base = 600 + 140 * i
    ring = sum(a * np.sin(2 * np.pi * base * r * t) * np.exp(-t / (0.12 / r ** 0.5))
               for r, a in [(1, 1), (2.7, 0.6), (5.2, 0.35), (8.9, 0.2)])
    x = mix(ring, crack(0.01, 3) * 1.2, blade(0.06) * 0.5,
            np.sin(2 * np.pi * 160 * t_axis(0.08)) * np.exp(-t_axis(0.08) / 0.02) * 0.5)
    save(f'hit_metal_{i + 1}', reverb(x, 0.2))

print('ok')
