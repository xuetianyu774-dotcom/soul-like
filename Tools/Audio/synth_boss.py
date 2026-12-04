"""Boss sounds (roar, shockwave, victory) and a two-layer boss music loop."""
import os, sys
import numpy as np
from scipy import signal
from scipy.io import wavfile

SR = 44100
SFX, MUSIC = sys.argv[1], sys.argv[2]
os.makedirs(MUSIC, exist_ok=True)
rng = np.random.default_rng(21)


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
def saw(f, t): return signal.sawtooth(2 * np.pi * np.cumsum(np.broadcast_to(f, t.shape)) / SR)


def reverb(x, wet, length=1.5, tau=0.4, tone=3000):
    ir = lp(noise(length), tone) * np.exp(-t_axis(length) / tau)
    ir /= np.sqrt(np.sum(ir ** 2))
    y = signal.fftconvolve(x, ir)[: len(x) + int(length * SR * 0.7)]
    return pad_to(x, len(y)) * (1 - wet) + y * wet


def save(folder, name, x, peak=0.9):
    fade = int(0.01 * SR)
    x = x.copy(); x[-fade:] *= np.linspace(1, 0, fade)
    x = x / np.max(np.abs(x)) * peak
    wavfile.write(os.path.join(folder, name + '.wav'), SR, (x * 32767).astype(np.int16))


def boom(dur, f0, f1, tau):
    t = t_axis(dur)
    f = f0 * (f1 / f0) ** (t / dur)
    return np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t / tau)


# ================= boss roar =================
d = 2.2
t = t_axis(d)
env = np.minimum(t / 0.25, 1) * np.exp(-np.maximum(t - 0.9, 0) / 0.45)
f = 52 + 14 * np.sin(2 * np.pi * 3.1 * t) + 6 * lp(noise(d), 8) * 40 + 25 * np.exp(-t / 0.4)
growl = saw(f, t) + 0.6 * saw(f * 1.01, t) + 0.4 * saw(f * 0.5, t)
vowel = mix(bp(growl, 350, 650) * 1.0, bp(growl, 800, 1300) * 0.7, bp(growl, 2200, 3000) * 0.25)
vowel = np.tanh(vowel * 3) * env
rasp = bp(noise(d), 1200, 5000) * env * (0.6 + 0.4 * np.sin(2 * np.pi * 27 * t)) * 0.25
grind = mix(*[at(hp(noise(0.004), 2500) * np.exp(-t_axis(0.004) / 0.001) * rng.uniform(0.2, 0.7), rng.uniform(0, 1.8))
              for _ in range(90)])
sub = boom(1.2, 70, 35, 0.4)
save(SFX, 'boss_roar_1', reverb(mix(vowel, rasp, grind * 0.4, sub * 0.8), 0.3, 1.8, 0.5))

# ================= shockwave =================
d = 1.8
rumble = lp(noise(d), 250) * np.exp(-t_axis(d) / 0.5)
crack = hp(noise(0.05), 1500) * np.exp(-t_axis(0.05) / 0.01)
debris = mix(*[at(bp(noise(0.03), 1500, 6000) * np.exp(-t_axis(0.03) / 0.006) * rng.uniform(0.1, 0.5),
                  0.05 + rng.uniform(0, 1.0) ** 1.5) for _ in range(40)])
save(SFX, 'shockwave_1', reverb(mix(boom(1.4, 75, 24, 0.45) * 1.6, rumble * 1.2, crack, debris * 0.6), 0.25, 1.6, 0.45))

# ================= victory =================
d = 6.0
t = t_axis(d)
gong = sum(a * np.sin(2 * np.pi * 73.4 * r * t) * np.exp(-t / (2.5 / r ** 0.6))
           for r, a in [(1, 1), (2.01, 0.5), (2.76, 0.4), (4.07, 0.25), (5.43, 0.15)])
chord_env = np.clip((t - 0.6) / 1.5, 0, 1) * np.exp(-np.maximum(t - 3.5, 0) / 1.0)
chord = sum(sum(saw(f * dt, t) for dt in (0.997, 1.0, 1.004)) for f in (146.8, 185.0, 220.0, 293.7))
chord = lp(chord, 1500) * chord_env * 0.12
save(SFX, 'victory_1', reverb(mix(gong, chord), 0.35, 2.5, 0.8))

# ================= boss music (two layers, same length, seamless loop) =================
BPM = 100
beat = 60 / BPM
bars = 8
L = bars * 4 * beat
N = int(L * SR)
T = np.arange(N) / SR
# Dm - Bb - Gm - A (two bars each)
chords = [(146.83, 174.61, 220.00), (116.54, 146.83, 174.61), (98.00, 116.54, 146.83), (110.00, 138.59, 164.81)]


def place(buf, x, start):
    i = int(start * SR)
    if i >= len(buf): return
    n = min(len(x), len(buf) - i)
    buf[i:i + n] += x[:n]
    if n < len(x):  # wrap around so the loop stays seamless
        buf[: len(x) - n] += x[n:]


def wrap_reverb(x, wet, length, tau, tone):
    y = reverb(x, wet, length, tau, tone)
    out = y[:N].copy()
    tail = y[N:]
    out[: len(tail)] += tail
    return out


# ---------- layer A: drone, choir pad, taiko, tolling bell ----------
A = np.zeros(N)
A += (np.sin(2 * np.pi * 36.71 * T) * 0.5 + lp(saw(73.42, T), 250) * 0.25)
choir = np.zeros(N)
for k, chord in enumerate(chords):
    start = k * 2 * 4 * beat
    dur = 2 * 4 * beat
    tt = t_axis(dur + 0.8)
    env = np.minimum(tt / 0.9, 1) * np.clip((dur + 0.8 - tt) / 0.8, 0, 1)
    voice = sum(sum(saw(f * dt, tt) for dt in (0.994, 1.0, 1.006)) for f in chord)
    voice = mix(bp(voice, 600, 900) * 1.0, bp(voice, 1000, 1400) * 0.5) * env * (1 + 0.04 * np.sin(2 * np.pi * 5 * tt))
    place(choir, voice, start)
A += choir * 0.35
for b in range(bars):
    place(A, boom(1.2, 95, 42, 0.28) * 1.4 + lp(noise(1.2), 300) * np.exp(-t_axis(1.2) / 0.1) * 0.5, b * 4 * beat)
    place(A, boom(1.0, 85, 42, 0.22) * 0.8, b * 4 * beat + 2 * beat)
bell_t = t_axis(5)
bell = sum(a * np.sin(2 * np.pi * 146.83 * r * bell_t) * np.exp(-bell_t / (1.8 / r ** 0.5))
           for r, a in [(1, 1), (2.0, 0.5), (2.4, 0.35), (3.0, 0.3), (4.2, 0.2)])
place(A, bell * 0.35, 0)
place(A, bell * 0.3, 4 * 4 * beat)
A = wrap_reverb(A, 0.3, 2.5, 0.7, 2500)

# ---------- layer B (phase 2): driving toms, snare, string ostinato, brass stabs ----------
B = np.zeros(N)
tom = lambda amp: (boom(0.35, 170, 85, 0.09) + lp(noise(0.35), 1200) * np.exp(-t_axis(0.35) / 0.03) * 0.4) * amp
for s in range(bars * 8):  # eighth notes
    accent = 1.0 if s % 4 == 0 else (0.7 if s % 2 == 0 else 0.45)
    place(B, tom(accent), s * beat / 2)
snare_t = t_axis(0.3)
snare = bp(noise(0.3), 1200, 6000) * np.exp(-snare_t / 0.06) + np.sin(2 * np.pi * 190 * snare_t) * np.exp(-snare_t / 0.04) * 0.6
for b in range(bars):
    place(B, snare * 0.6, b * 4 * beat + beat)
    place(B, snare * 0.6, b * 4 * beat + 3 * beat)
for k, chord in enumerate(chords):
    for s in range(2 * 16):  # sixteenth-note ostinato
        f = chord[0] * 2 if s % 4 in (0, 3) else chord[2] * 2
        nt = t_axis(beat / 4 * 0.9)
        note = lp(saw(f, nt) + 0.5 * saw(f * 1.005, nt), 2600) * np.exp(-nt / 0.08)
        place(B, note * 0.18, k * 2 * 4 * beat + s * beat / 4)
    for bar in range(2):
        st = t_axis(0.6)
        stab = sum(saw(f * dt, st) for f in chord for dt in (0.996, 1.004))
        cutoff_env = np.exp(-st / 0.15)
        stab = (lp(stab, 3000) * cutoff_env + lp(stab, 600) * (1 - cutoff_env)) * np.exp(-st / 0.25)
        place(B, stab * 0.12, (k * 2 + bar) * 4 * beat)
B = wrap_reverb(B, 0.2, 1.5, 0.35, 4000)

peak = max(np.max(np.abs(A)), np.max(np.abs(A + B)))
for name, x, g in (('boss_phase1', A, 0.85), ('boss_phase2', B, 0.85)):
    y = x / peak * g
    wavfile.write(os.path.join(MUSIC, name + '.wav'), SR, (y * 32767).astype(np.int16))
print('ok', round(L, 2), 's loop')
