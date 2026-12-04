"""Softer footsteps (boots on stone, muffled) and metal-pipe climbing sounds."""
import os, sys
import numpy as np
from scipy import signal
from scipy.io import wavfile

SR = 44100
OUT = sys.argv[1]
rng = np.random.default_rng(5)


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


# ---------- footsteps: heel thud + clear sole contact, highs kept gentle ----------
for i in range(4):
    d = 0.22
    f = 105 + 10 * i + rng.uniform(-6, 6)
    tt = t_axis(0.1)
    heel = np.sin(2 * np.pi * np.cumsum(np.linspace(f, f * 0.6, len(tt))) / SR) * env(0.1, 0.003, 0.02)
    tap = lp(bp(noise(0.02), 700, 2600), 2600) * env(0.02, 0.0012, 0.004)       # crisp contact: boot heel hits stone
    sole = lp(bp(noise(d), 220, 2200), 2000) * env(d, 0.004, 0.028)            # sole on stone, readable but soft
    toe = lp(bp(noise(0.1), 350, 2000), 1800) * env(0.1, 0.003, 0.018)         # toe lands right after the heel
    grit = lp(bp(noise(0.09), 1800, 3500), 3200) * env(0.09, 0.002, 0.012) * 0.1  # a little dust / sand
    x = mix(heel * 0.8, tap * 0.7, sole * 0.8, at(toe * 0.6, 0.03 + rng.uniform(0, 0.015)), at(grit, 0.008))
    x = lp(x, 3500)
    save(f'footstep_{i + 1}', reverb(x, 0.1, 0.8, 0.2, 3500), 0.5)


# ---------- climbing a metal pipe: hand / boot grabs a hollow pipe ----------
def pipe_ring(f0, tau, d=0.6):
    """Hollow tube: bending modes of a pipe (inharmonic), the higher ones die faster."""
    t = t_axis(d)
    modes = [(1.0, 1.0), (2.76, 0.55), (5.40, 0.3), (8.93, 0.15)]
    return sum(a * np.sin(2 * np.pi * f0 * r * t + rng.uniform(0, 6)) * np.exp(-t / (tau / r ** 0.7))
               for r, a in modes)


for i in range(5):
    f0 = rng.uniform(300, 420)
    slap = lp(bp(noise(0.03), 400, 3500), 3000) * env(0.03, 0.001, 0.006)   # palm / glove on metal: dull, not a click
    ring = pipe_ring(f0, rng.uniform(0.12, 0.2)) * 0.35
    body = bp(noise(0.25), f0 * 0.9, f0 * 1.1) * env(0.25, 0.002, 0.07) * 0.6  # hollow "tong" of the tube
    bracket = at(pipe_ring(f0 * 2.3, 0.03, 0.1) * 0.12, 0.012 + rng.uniform(0, 0.01))  # wall bracket rattles a little
    grip = at(lp(bp(noise(0.12), 800, 2500), 2000) * env(0.12, 0.02, 0.04) * 0.15, 0.02)  # hand tightening
    x = mix(slap * 1.2, ring, body, bracket, grip)
    x = lp(x, 4500)
    save(f'ladder_{i + 1}', reverb(x, 0.15, 0.9, 0.22, 3000), 0.6)
print('ok')
