"""Procedurally synthesize the soul-like sound effects (mono 16-bit 44.1 kHz WAV)."""
import os, sys
import numpy as np
from scipy import signal
from scipy.io import wavfile

SR = 44100
OUT = sys.argv[1]
os.makedirs(OUT, exist_ok=True)
rng = np.random.default_rng(7)


def t_axis(dur):
    return np.arange(int(dur * SR)) / SR


def noise(dur):
    return rng.standard_normal(int(dur * SR))


def bp(x, lo, hi, order=2):
    sos = signal.butter(order, [lo, hi], btype='band', fs=SR, output='sos')
    return signal.sosfilt(sos, x)


def lp(x, f, order=2):
    return signal.sosfilt(signal.butter(order, f, btype='low', fs=SR, output='sos'), x)


def hp(x, f, order=2):
    return signal.sosfilt(signal.butter(order, f, btype='high', fs=SR, output='sos'), x)


def env_ad(n, attack, decay_tau):
    t = np.arange(n) / SR
    a = np.clip(t / max(attack, 1e-4), 0, 1)
    d = np.exp(-np.maximum(t - attack, 0) / decay_tau)
    return a * d


def sweep_bp(x, f0, f1, q=1.5, steps=64):
    """Band-pass whose centre glides f0 -> f1 (block-wise)."""
    out = np.zeros_like(x)
    n = len(x)
    edges = np.linspace(0, n, steps + 1).astype(int)
    zi = None
    for i in range(steps):
        f = f0 * (f1 / f0) ** (i / (steps - 1))
        lo, hi = f / (1 + 1 / q), min(f * (1 + 1 / q), SR / 2 - 100)
        sos = signal.butter(2, [lo, hi], btype='band', fs=SR, output='sos')
        if zi is None:
            zi = np.zeros((sos.shape[0], 2))
        out[edges[i]:edges[i + 1]], zi = signal.sosfilt(sos, x[edges[i]:edges[i + 1]], zi=zi)
    return out


def sine_sweep(dur, f0, f1, tau):
    t = t_axis(dur)
    f = f0 * (f1 / f0) ** (t / dur)
    ph = 2 * np.pi * np.cumsum(f) / SR
    return np.sin(ph) * np.exp(-t / tau)


def reverb(x, wet=0.2, length=0.9, tau=0.25, tone=3000):
    ir = lp(noise(length), tone) * np.exp(-t_axis(length) / tau)
    ir /= np.sqrt(np.sum(ir ** 2))
    y = signal.fftconvolve(x, ir)[: len(x) + int(length * SR * 0.6)]
    dry = np.pad(x, (0, len(y) - len(x)))
    return dry * (1 - wet) + y * wet


def pad_to(x, n):
    return np.pad(x, (0, max(0, n - len(x))))[:n]


def mix(*parts):
    n = max(len(p) for p in parts)
    return sum(pad_to(p, n) for p in parts)


def at(x, delay):
    return np.pad(x, (int(delay * SR), 0))


def save(name, x, peak=0.9):
    x = np.asarray(x, dtype=np.float64)
    fade = min(len(x), int(0.01 * SR))
    x[-fade:] *= np.linspace(1, 0, fade)
    m = np.max(np.abs(x)) or 1
    x = x / m * peak
    wavfile.write(os.path.join(OUT, name + '.wav'), SR, (x * 32767).astype(np.int16))


# ---------- swings (whoosh) ----------
for i in range(3):
    d = 0.28 + 0.04 * i
    n = noise(d)
    w = sweep_bp(n, 500 + 150 * i, 2600 + 300 * i, q=2.2) * signal.windows.tukey(len(n), 0.9) ** 1.5
    save(f'swing_light_{i + 1}', reverb(w, 0.12), 0.7)
for i in range(2):
    d = 0.45 + 0.05 * i
    n = noise(d)
    w = sweep_bp(n, 220 + 40 * i, 1400, q=1.6) * signal.windows.tukey(len(n), 0.95) ** 1.3
    w += 0.4 * lp(noise(d), 300) * signal.windows.hann(len(n))
    save(f'swing_heavy_{i + 1}', reverb(w, 0.15), 0.8)

# ---------- player hits a skeleton: bone crack + thump ----------
for i in range(3):
    thump = sine_sweep(0.25, 150 - 15 * i, 55, 0.06)
    crack = hp(noise(0.12), 1800) * env_ad(int(0.12 * SR), 0.001, 0.02 + 0.005 * i)
    rattle = mix(*[at(bp(noise(0.03), 2500, 7000) * env_ad(int(0.03 * SR), 0.0005, 0.006),
                     0.02 + rng.uniform(0, 0.09)) * rng.uniform(0.2, 0.5) for _ in range(6)])
    body = lp(noise(0.2), 900) * env_ad(int(0.2 * SR), 0.002, 0.05)
    save(f'hit_bone_{i + 1}', reverb(mix(thump * 1.2, crack * 0.8, rattle, body * 0.6), 0.15))
for i in range(2):  # heavy hits: deeper, longer
    thump = sine_sweep(0.45, 110 - 10 * i, 38, 0.12)
    crack = hp(noise(0.2), 1200) * env_ad(int(0.2 * SR), 0.001, 0.035)
    body = lp(noise(0.4), 600) * env_ad(int(0.4 * SR), 0.002, 0.09)
    save(f'hit_heavy_{i + 1}', reverb(mix(thump * 1.5, crack * 0.7, body * 0.8), 0.2))

# ---------- player gets hit: armour thud ----------
for i in range(3):
    thump = sine_sweep(0.3, 120 + 10 * i, 50, 0.07)
    clank = sum(np.sin(2 * np.pi * f * t_axis(0.3)) * np.exp(-t_axis(0.3) / 0.05) * a
                for f, a in [(310 + 20 * i, 0.3), (740, 0.15), (1530, 0.08)])
    body = lp(noise(0.25), 1200) * env_ad(int(0.25 * SR), 0.001, 0.04)
    save(f'hit_player_{i + 1}', reverb(mix(thump * 1.3, clank, body * 0.7), 0.15))

# ---------- shield block: metal clang ----------
def clang(dur, base, tau, partials=((1, 1), (2.76, 0.6), (5.40, 0.4), (8.93, 0.25), (13.3, 0.15))):
    t = t_axis(dur)
    x = sum(a * np.sin(2 * np.pi * base * r * t + rng.uniform(0, 6)) * np.exp(-t / (tau / (1 + 0.15 * r)))
            for r, a in partials)
    trans = hp(noise(0.03), 2000) * env_ad(int(0.03 * SR), 0.0005, 0.006)
    return mix(x, trans * 1.5)

for i in range(3):
    c = clang(0.9, 380 + 45 * i, 0.35)
    save(f'block_{i + 1}', reverb(mix(c, sine_sweep(0.15, 140, 70, 0.04) * 0.6), 0.25), 0.8)
gb = mix(clang(1.4, 260, 0.6), clang(1.4, 410, 0.4) * 0.6, sine_sweep(0.6, 90, 35, 0.2) * 1.6,
         lp(noise(0.5), 500) * env_ad(int(0.5 * SR), 0.002, 0.12))
save('guard_break_1', reverb(gb, 0.3))

# ---------- backstab: stab + wet squelch + deep impact ----------
stab = hp(noise(0.08), 1500) * env_ad(int(0.08 * SR), 0.001, 0.015)
squelch = bp(noise(0.35), 250, 1200) * env_ad(int(0.35 * SR), 0.01, 0.08)
squelch *= 1 + 0.6 * np.sin(2 * np.pi * 23 * t_axis(0.35))
impact = sine_sweep(0.7, 90, 30, 0.2)
save('backstab_1', reverb(mix(stab, at(squelch, 0.02) * 0.9, impact * 1.6), 0.25))

# ---------- kick ----------
for i in range(2):
    k = mix(sine_sweep(0.22, 170 - 20 * i, 60, 0.05) * 1.3,
            lp(noise(0.15), 1500) * env_ad(int(0.15 * SR), 0.001, 0.025))
    save(f'kick_{i + 1}', reverb(k, 0.12))

# ---------- footsteps on stone ----------
for i in range(4):
    d = 0.16
    scuff = bp(noise(d), 300 + 80 * i, 3000) * env_ad(int(d * SR), 0.002, 0.025)
    heel = sine_sweep(0.08, 110 + 12 * i, 60, 0.02)
    grit = hp(noise(0.05), 4000) * env_ad(int(0.05 * SR), 0.001, 0.008) * 0.3
    save(f'footstep_{i + 1}', reverb(mix(scuff, heel * 0.7, at(grit, 0.01)), 0.1), 0.6)

# ---------- roll: armour rustle + landing ----------
for i in range(2):
    d = 0.55
    rustle = bp(noise(d), 600, 5000) * signal.windows.hann(int(d * SR)) ** 0.8
    rustle *= 1 + 0.5 * np.sin(2 * np.pi * (9 + i) * t_axis(d))
    land = at(sine_sweep(0.2, 120, 50, 0.05) + lp(noise(0.2), 800) * env_ad(int(0.2 * SR), 0.002, 0.04), 0.33)
    save(f'roll_{i + 1}', reverb(mix(rustle * 0.6, land), 0.12), 0.7)

# ---------- enemy (skeleton) death: bones collapsing ----------
parts = []
for _ in range(28):
    clk = bp(noise(0.04), rng.uniform(1500, 3500), 8000) * env_ad(int(0.04 * SR), 0.0005, rng.uniform(0.005, 0.015))
    parts.append(at(clk * rng.uniform(0.2, 0.8), rng.uniform(0, 0.9) ** 1.5))
parts.append(at(sine_sweep(0.4, 100, 40, 0.1) * 1.2, 0.55))
parts.append(at(lp(noise(0.5), 700) * env_ad(int(0.5 * SR), 0.005, 0.12), 0.55))
save('enemy_death_1', reverb(mix(*parts), 0.25))

# ---------- player death: low boom + dark swell ----------
t = t_axis(3.0)
boom = sine_sweep(3.0, 70, 28, 0.8)
swell = lp(noise(3.0), 400) * np.sin(np.pi * np.clip(t / 3.0, 0, 1)) ** 2
drone = sum(np.sin(2 * np.pi * f * t) for f in (55, 55.7, 82.4)) * np.exp(-t / 1.2) * 0.3
save('player_death_1', reverb(mix(boom * 1.4, swell * 0.5, drone), 0.35, 1.5, 0.5))

# ---------- heal: rising shimmer ----------
t = t_axis(1.2)
env = np.sin(np.pi * t / 1.2) ** 1.5
sh = sum(np.sin(2 * np.pi * f * (1 + 0.15 * t) * t) * a for f, a in [(523, 0.5), (784, 0.4), (1046, 0.3), (1568, 0.2)])
sh *= env * (1 + 0.3 * np.sin(2 * np.pi * 7 * t))
save('heal_1', reverb(sh, 0.4, 1.2, 0.4), 0.55)

# ---------- bonfire lit: fire whoosh + crackle ----------
d = 1.6
t = t_axis(d)
whoosh = sweep_bp(noise(d), 200, 1500, q=1.0) * np.minimum(t / 0.25, 1) * np.exp(-np.maximum(t - 0.25, 0) / 0.5)
crackle = mix(*[at(hp(noise(0.01), 2000) * env_ad(int(0.01 * SR), 0.0002, 0.002) * rng.uniform(0.2, 1), rng.uniform(0.1, 1.5))
              for _ in range(40)])
save('bonfire_lit_1', reverb(mix(whoosh, crackle * 0.6), 0.2), 0.75)

# ---------- rest: soft low chord ----------
t = t_axis(2.2)
ch = sum(np.sin(2 * np.pi * f * t) * a for f, a in [(196, 0.5), (293.7, 0.35), (392, 0.25), (587, 0.1)])
ch *= np.minimum(t / 0.3, 1) * np.exp(-t / 0.9)
save('rest_1', reverb(ch, 0.4, 1.5, 0.5), 0.5)

# ---------- shortcut door: creak + thud ----------
d = 1.4
t = t_axis(d)
f = 90 + 40 * np.sin(2 * np.pi * 0.6 * t) + 15 * rng.standard_normal(len(t)).cumsum() / 400
creak = signal.sawtooth(2 * np.pi * np.cumsum(f) / SR) * (0.5 + 0.5 * (rng.random(len(t)) > 0.3))
creak = bp(creak, 300, 2500) * signal.windows.tukey(len(t), 0.4) * 0.5
thud = at(mix(sine_sweep(0.4, 90, 40, 0.1) * 1.5, lp(noise(0.3), 500) * env_ad(int(0.3 * SR), 0.002, 0.06)), 1.15)
save('door_open_1', reverb(mix(creak, thud), 0.25), 0.8)

# ---------- fog gate: airy swell ----------
d = 1.3
t = t_axis(d)
fog = sweep_bp(noise(d), 300, 3500, q=0.8) * np.sin(np.pi * t / d) ** 2
fog += 0.3 * sum(np.sin(2 * np.pi * f * t) for f in (220, 330.5)) * np.sin(np.pi * t / d) ** 3
save('fog_pass_1', reverb(fog, 0.35, 1.2, 0.4), 0.6)

# ---------- souls retrieved: arpeggio ----------
parts = []
for k, f in enumerate((392, 523, 659, 784, 1046)):
    tt = t_axis(1.2)
    parts.append(at(np.sin(2 * np.pi * f * tt) * np.exp(-tt / 0.4) * 0.5, k * 0.07))
save('souls_1', reverb(mix(*parts), 0.35, 1.2, 0.4), 0.5)

# ---------- ambient dungeon loop (seamless) ----------
d = 24.0
n = int(d * SR)
t = np.arange(n) / SR
wind = lp(noise(d + 2), 500)[: n]
wind = bp(noise(d), 120, 700) * (0.6 + 0.4 * np.sin(2 * np.pi * t / 8.0) ** 2)  # slow gusts (8 s period divides 24 s)
drone = sum(a * np.sin(2 * np.pi * f * t + p) for f, a, p in
            [(41.25, 0.5, 0), (55.0, 0.35, 1), (55.25, 0.35, 2), (82.5, 0.12, 3)])  # integer cycles per 24 s
drips = mix(*[at(np.sin(2 * np.pi * fq * t_axis(0.3) * (1 + 0.6 * np.exp(-t_axis(0.3) / 0.02))) *
               np.exp(-t_axis(0.3) / 0.06) * 0.15, rng.uniform(0.5, d - 2))
            for fq in rng.uniform(900, 1800, 7)])
amb = mix(wind * 0.5, drone, drips)[:n]
amb = reverb(amb, 0.3, 2.0, 0.7, 2000)
tail = amb[n:]
amb = amb[:n].copy()
amb[: len(tail)] += tail  # wrap the reverb tail to the start so the loop is seamless
x = amb / np.max(np.abs(amb)) * 0.5
wavfile.write(os.path.join(OUT, 'ambient_dungeon.wav'), SR, (x * 32767).astype(np.int16))

print('done:', len(os.listdir(OUT)), 'files')
