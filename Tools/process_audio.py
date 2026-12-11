"""Turns the raw ElevenLabs downloads in Web/audio_raw into game-ready clips in Web/public/assets/audio.

- one-shots: leading/trailing silence trimmed, short fade-out, loudness matched
- footsteps / creaks: every separate hit inside a take is cut out as its own clip
- loops and music: kept whole (generated as seamless loops), loudness matched
- voice lines (audio_raw/vo): trimmed and loudness matched
Writes audio/manifest.json listing every clip (with duration) so the game knows what exists.

usage: python -I Tools/process_audio.py
"""
import json
import os
import subprocess
import sys

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
RAW = os.path.join(ROOT, 'Web', 'audio_raw')
OUT = os.path.join(ROOT, 'Web', 'public', 'assets', 'audio')
SR = 44100
FFMPEG = 'ffmpeg'


def load(path, stereo=False):
    ch = 2 if stereo else 1
    p = subprocess.run([FFMPEG, '-v', 'error', '-i', path, '-f', 'f32le', '-ac', str(ch), '-ar', str(SR), '-'],
                       capture_output=True, check=True)
    a = np.frombuffer(p.stdout, dtype=np.float32).copy()
    return a.reshape(-1, ch) if stereo else a


def save(a, path, kbps=96):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    ch = a.shape[1] if a.ndim == 2 else 1
    subprocess.run([FFMPEG, '-v', 'error', '-y', '-f', 'f32le', '-ac', str(ch), '-ar', str(SR), '-i', '-',
                    '-c:a', 'libmp3lame', '-b:a', f'{kbps * ch}k', path],
                   input=np.ascontiguousarray(a, dtype=np.float32).tobytes(), check=True)
    return len(a) / SR


def env(a, win=0.01):
    m = np.abs(a if a.ndim == 1 else a.mean(axis=1))
    n = max(1, int(win * SR))
    return np.convolve(m, np.ones(n) / n, mode='same')


def loudness(a, rms_db=-20.0, peak_db=-1.0):
    x = a if a.ndim == 1 else a.mean(axis=1)
    e = env(x, 0.05)
    active = x[e > e.max() * 0.1] if e.max() > 0 else x
    rms = np.sqrt(np.mean(active ** 2)) + 1e-9
    g = 10 ** (rms_db / 20) / rms
    peak = np.abs(a).max() * g
    if peak > 10 ** (peak_db / 20):
        g *= 10 ** (peak_db / 20) / peak
    return a * g


def fade(a, fin=0.005, fout=0.05):
    a = a.copy()
    i, o = int(fin * SR), min(int(fout * SR), len(a) // 2)
    w = (slice(None),) if a.ndim == 1 else (slice(None), None)
    if i: a[:i] *= np.linspace(0, 1, i)[w]
    if o: a[-o:] *= np.linspace(1, 0, o)[w]
    return a


def trim(a, thresh=0.03, pre=0.02, post=0.15):
    e = env(a)
    idx = np.where(e > e.max() * thresh)[0]
    if len(idx) == 0: return a
    s = max(0, idx[0] - int(pre * SR)); t = min(len(a), idx[-1] + int(post * SR))
    return a[s:t]


def hits(a, length, gap=0.22, thresh=0.25):
    """Cut every separate transient (a footstep) out of a take."""
    e = env(a, 0.008)
    above = e > e.max() * thresh
    out, i, n = [], 0, len(a)
    while i < n:
        if above[i]:
            s = max(0, i - int(0.012 * SR))
            seg = a[s:s + int(length * SR)]
            if len(seg) > 0.15 * SR: out.append(seg)
            i = s + int(max(gap, length * 0.8) * SR)
        else:
            i += 1
    return out


def events(a, min_len=0.35, max_len=4.0, thresh=0.12, merge=0.35):
    """Split a long take into its separate sound events (creaks)."""
    e = env(a, 0.03)
    on = e > e.max() * thresh
    segs, runs = [], []
    idx = np.flatnonzero(on)
    if len(idx):
        s = idx[0]; p = idx[0]
        for k in idx[1:]:
            if k - p > merge * SR: runs.append((s, p)); s = k
            p = k
        runs.append((s, p))
    for s, t in runs:
        s = max(0, s - int(0.05 * SR)); t = min(len(a), t + int(0.25 * SR))
        if min_len * SR <= t - s <= max_len * SR: segs.append(a[s:t])
    return segs


manifest = {'sfx': {}, 'bgm': {}, 'vo': {}}


def put(kind, name, a, kbps=96):
    d = save(a, os.path.join(OUT, kind, name + '.mp3'), kbps)
    manifest[kind][name] = round(d, 3)


def raw(name):
    return os.path.join(RAW, name + '.mp3')


def takes(prefix):
    fs = sorted(f[:-4] for f in os.listdir(RAW) if f.endswith('.mp3') and (f[:-4] == prefix or f[:-4].startswith(prefix + '_')) and f[len(prefix)] in '._')
    return [f for f in fs if f == prefix or f[len(prefix) + 1:].isdigit()]


# ---------------------------------------------------------------- footsteps: every hit becomes a clip
for prefix, length, keep, db in [('heavy_step', 0.6, 6, -16), ('step_wood', 0.45, 6, -20), ('snow_step', 0.42, 6, -21)]:
    allh = []
    for t in takes(prefix):
        allh += hits(load(raw(t)), length)
    allh.sort(key=lambda h: -np.abs(h).max())   # strongest first, the faint tails are usually junk
    allh = allh[:keep]
    for i, h in enumerate(allh):
        put('sfx', f'{prefix}_{i + 1}', fade(loudness(h, db), 0.004, 0.12))
    print(prefix, len(allh), 'hits')

# ---------------------------------------------------------------- creaks: separate events
cr = []
for t in takes('creak'):
    cr += events(load(raw(t)))
cr.sort(key=lambda s: -np.abs(s).max())
for i, s in enumerate(cr[:5]):
    put('sfx', f'creak_{i + 1}', fade(loudness(s, -20), 0.02, 0.25))
print('creak', min(5, len(cr)), 'events')

# ---------------------------------------------------------------- one-shots
ONESHOT = {'howl': -16, 'scream': -14, 'click': -20, 'pickup': -20, 'key_jingle': -20, 'pour': -21, 'door_slam': -15,
           'unlock': -18, 'power_up': -18, 'generator_start': -17, 'engine_die': -17, 'stinger': -14, 'car_door': -17}
for base, db in ONESHOT.items():
    for t in takes(base):
        a = trim(load(raw(t)))
        put('sfx', t, fade(loudness(a, db), 0.003, 0.3 if base in ('howl', 'door_slam', 'stinger', 'scream') else 0.08))
    print(base, takes(base))

# ---------------------------------------------------------------- loops (whole, seamless as generated)
LOOPS = {'wind_loop': (-20, True), 'breath_loop': (-19, False), 'heartbeat_loop': (-17, False), 'generator_loop': (-18, False),
         'car_engine_loop': (-19, False), 'radio_static_loop': (-24, False), 'panting_loop': (-20, False), 'hum_loop': (-24, False)}
for base, (db, st) in LOOPS.items():
    for t in takes(base):
        put('sfx', t, loudness(load(raw(t), st), db))
    print(base, takes(base))

for base in ('bgm_drive', 'bgm_mansion', 'bgm_chase'):
    for t in takes(base):
        put('bgm', t, loudness(load(raw(t), True), -21), 80)
    print(base, takes(base))

# ---------------------------------------------------------------- voices
vdir = os.path.join(RAW, 'vo')
for f in sorted(os.listdir(vdir)):
    if not f.endswith('.mp3'): continue
    a = trim(load(os.path.join(vdir, f)), 0.02, 0.03, 0.25)
    put('vo', f[:-4], fade(loudness(a, -18), 0.01, 0.1), 64)
print('vo', len(manifest['vo']))

with open(os.path.join(OUT, 'manifest.json'), 'w') as fh:
    json.dump(manifest, fh, indent=1, sort_keys=True)
print('done', sum(len(v) for v in manifest.values()), 'clips')
