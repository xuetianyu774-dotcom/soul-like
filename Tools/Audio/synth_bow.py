"""Bow sounds for the skeleton archer: drawing the bow (wood creak), the release, the arrow hitting stone."""
import os, sys
import numpy as np
from scipy import signal
from scipy.io import wavfile

SR = 44100
OUT = sys.argv[1]
rng = np.random.default_rng(11)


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


def env(d, attack, tau):
    t = t_axis(d)
    return np.minimum(t / max(attack, 1e-4), 1) * np.exp(-t / tau)


def sweep(f0, f1, d):
    """Sine whose pitch slides from f0 to f1."""
    f = np.linspace(f0, f1, int(d * SR))
    return np.sin(2 * np.pi * np.cumsum(f) / SR)


def reverb(x, wet, length=0.8, tau=0.2, tone=2500):
    ir = lp(noise(length), tone) * np.exp(-t_axis(length) / tau)
    ir /= np.sqrt(np.sum(ir ** 2))
    y = signal.fftconvolve(x, ir)[: len(x) + int(length * SR * 0.5)]
    return pad_to(x, len(y)) * (1 - wet) + y * wet


def save(name, x, peak):
    fade = int(0.01 * SR)
    x = x.copy(); x[-fade:] *= np.linspace(1, 0, fade)
    x = x / np.max(np.abs(x)) * peak
    wavfile.write(os.path.join(OUT, name + '.wav'), SR, (x * 32767).astype(np.int16))


# ---------- drawing the bow: wood creak (stick-slip) + string tension ----------
# Stick-slip friction is a train of tiny clicks that get faster as the tension rises;
# each click rings the wood's resonances, which is what makes it sound like a creak.
for i in range(2):
    d = 0.95
    n = int(d * SR)
    clicks = np.zeros(n)
    t, k = 0.06, 0
    while t < d - 0.08:
        progress = t / d
        rate = 16 + 45 * progress ** 1.3 + rng.uniform(-4, 4)
        amp = min(1.0, progress * 3) * (0.6 + 0.4 * rng.random())
        clicks[int(t * SR)] = amp
        t += 1 / rate
        k += 1
    modes = [(380 + 20 * i, 1.0), (880 + 30 * i, 0.7), (1750, 0.35), (2900, 0.15)]
    creak = sum(bp(clicks, f * 0.9, f * 1.1, 2) * g for f, g in modes)
    creak = lp(creak, 4000)
    # fingers on the string and the string stretching: soft noise that rises
    tension = bp(noise(d), 1500, 4500) * np.linspace(0, 1, n) ** 2 * 0.05
    groan = sweep(120, 150, d) * np.linspace(0.2, 1, n) * 0.04
    x = mix(creak, tension, groan) * np.minimum(t_axis(d) / 0.05, 1)
    save(f'bow_draw_{i + 1}', reverb(x, 0.15, 0.6, 0.15, 3000), 0.45)


# ---------- release: string snap + limb thud + string thrum + arrow whoosh ----------
for i in range(3):
    f0 = 98 + 9 * i + rng.uniform(-4, 4)
    snap = hp(noise(0.006), 2500) * env(0.006, 0.0002, 0.0015)
    thud = sweep(190, 85, 0.12) * env(0.12, 0.001, 0.035)
    th = t_axis(0.35)
    thrum = sum(np.sin(2 * np.pi * f0 * h * th + rng.uniform(0, 6)) / h ** 1.2 for h in range(1, 9))
    thrum *= np.exp(-th / 0.055) * (1 + 0.3 * np.sin(2 * np.pi * 31 * th))   # buzz as the string settles
    knock = sum(np.sin(2 * np.pi * f * t_axis(0.08)) * g for f, g in [(310, 1), (770, 0.6), (1520, 0.3)]) \
        * env(0.08, 0.0005, 0.018)
    wd = 0.3
    whoosh = noise(wd)
    centre = np.linspace(1700, 650, len(whoosh))
    whoosh = sum(bp(whoosh, c * 0.7, c * 1.4) for c in (1700, 1100, 700)) / 3
    whoosh *= env(wd, 0.01, 0.07) * (centre / 1700)
    x = mix(snap * 0.6, thud * 0.9, thrum * 0.35, knock * 0.4, at(whoosh * 0.5, 0.01))
    save(f'bow_release_{i + 1}', reverb(x, 0.12, 0.6, 0.15, 3500), 0.75)


# ---------- arrow hitting stone / wood: click + thunk + the shaft vibrating ("doink") ----------
for i in range(3):
    click = hp(noise(0.005), 1500) * env(0.005, 0.0002, 0.001)
    thunk = sweep(230 + 15 * i, 115, 0.1) * env(0.1, 0.001, 0.03)
    tv = t_axis(0.45)
    wobble = 21 + 3 * i + rng.uniform(-1, 1)
    shaft = (np.sin(2 * np.pi * (640 + 25 * i) * tv) * 0.6 + np.sin(2 * np.pi * 1630 * tv) * 0.3) \
        * (0.5 + 0.5 * np.sin(2 * np.pi * wobble * tv)) * np.exp(-tv / 0.11)
    grit = bp(noise(0.06), 2000, 5000) * env(0.06, 0.001, 0.015)
    x = mix(click * 0.7, thunk * 0.9, at(shaft * 0.3, 0.004), grit * 0.25)
    save(f'arrow_hit_{i + 1}', reverb(x, 0.15, 0.7, 0.18, 3000), 0.7)

print('bow sounds written to', OUT)
