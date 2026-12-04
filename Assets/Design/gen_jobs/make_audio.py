# -*- coding: utf-8 -*-
"""Synthesize all SFX/BGM for WarOfTheArmsDealers as 16-bit mono WAV."""
import numpy as np, wave, os

BASE = r"D:\UnityGames\WarOfTheArmsDealers\Assets\Resources\Art\Audio"
SR = 22050
rng = np.random.default_rng(42)

def save_wav(name, data):
    data = np.clip(data, -1.0, 1.0)
    pcm = (data * 32767).astype(np.int16)
    p = os.path.join(BASE, name + ".wav")
    with wave.open(p, "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR)
        w.writeframes(pcm.tobytes())
    print("saved", p, f"{len(data)/SR:.2f}s")

def t(dur):
    return np.arange(int(SR * dur)) / SR

def env_exp(x, decay):
    return np.exp(-x * decay)

def tone(freq, dur, decay=6.0, wave_type="sine", vol=0.5, vib=0.0):
    x = t(dur)
    f = freq * (1 + vib * np.sin(2 * np.pi * 5.5 * x))
    ph = 2 * np.pi * np.cumsum(f) / SR
    if wave_type == "sine":
        s = np.sin(ph)
    elif wave_type == "square":
        s = np.sign(np.sin(ph))
    elif wave_type == "saw":
        s = 2 * ((ph / (2 * np.pi)) % 1) - 1
    elif wave_type == "tri":
        s = 2 * np.abs(2 * ((ph / (2 * np.pi)) % 1) - 1) - 1
    return vol * s * env_exp(x, decay)

def noise(dur, decay=8.0, vol=0.5, low=None, high=None):
    x = t(dur)
    n = rng.standard_normal(len(x))
    # simple one-pole lowpass for body
    if low:
        a = min(0.99, low)
        out = np.zeros_like(n)
        acc = 0.0
        for i in range(len(n)):
            acc = a * acc + (1 - a) * n[i]
            out[i] = acc
        n = out
    return vol * n * env_exp(x, decay)

def mix(*parts):
    n = max(len(p) for p in parts)
    out = np.zeros(n)
    for p in parts:
        out[:len(p)] += p
    m = np.max(np.abs(out))
    return out / m * 0.9 if m > 0.9 else out

def delay(part, sec):
    pad = np.zeros(int(SR * sec))
    return np.concatenate([pad, part])

# sfx_craft: two metallic hammer clanks
hit1 = mix(tone(1320, 0.25, 18, "sine", 0.5), tone(2093, 0.2, 22, "sine", 0.35),
           tone(3180, 0.12, 30, "sine", 0.2), noise(0.06, 40, 0.4))
hit2 = mix(tone(1180, 0.3, 16, "sine", 0.5), tone(1975, 0.22, 20, "sine", 0.3),
           noise(0.06, 40, 0.35))
save_wav("sfx_craft", mix(hit1, delay(hit2, 0.32)))

# sfx_sell: coin ding-ding
save_wav("sfx_sell", mix(tone(1568, 0.3, 10, "sine", 0.5), tone(3136, 0.25, 12, "sine", 0.2),
                         delay(mix(tone(2093, 0.35, 9, "sine", 0.5), tone(4186, 0.2, 14, "sine", 0.15)), 0.12)))

# sfx_backfire: ka-boom with metallic rattle
boom = mix(noise(0.8, 5.5, 0.9, low=0.35), tone(70, 0.5, 7, "sine", 0.9),
           tone(55, 0.7, 5, "sine", 0.7), noise(0.15, 25, 0.5, low=0.9))
rattle = mix(tone(2400, 0.1, 25, "sine", 0.2), tone(3100, 0.08, 30, "sine", 0.15))
save_wav("sfx_backfire", mix(boom, delay(rattle, 0.18), delay(rattle, 0.3)))

# sfx_click: short tick
save_wav("sfx_click", mix(tone(1900, 0.05, 60, "sine", 0.5), noise(0.03, 60, 0.25)))

# sfx_error: low double buzz
buzz = tone(140, 0.09, 3, "square", 0.32)
save_wav("sfx_error", mix(buzz, delay(tone(110, 0.11, 3, "square", 0.32), 0.11)))

# sfx_bid_open: auction bell struck twice
bell = mix(tone(880, 0.6, 4.5, "sine", 0.5), tone(1320, 0.4, 6, "sine", 0.25), tone(2217, 0.3, 8, "sine", 0.12))
save_wav("sfx_bid_open", mix(bell, delay(bell * 0.8, 0.35)))

# sfx_bid_win: little fanfare arpeggio C5 E5 G5 C6
notes = [523.25, 659.25, 783.99, 1046.5]
out = np.zeros(0)
for i, f in enumerate(notes):
    out = np.concatenate([out, tone(f, 0.16, 4, "square", 0.28)])
tail = tone(1046.5, 0.5, 4, "square", 0.25) + tone(1318.5, 0.5, 4, "sine", 0.15)
save_wav("sfx_bid_win", np.concatenate([out, tail]))

# sfx_blacklist: ominous low two-note descent
save_wav("sfx_blacklist", mix(tone(196, 0.35, 4, "saw", 0.4), tone(98, 0.4, 4, "sine", 0.5),
                              delay(mix(tone(147, 0.4, 4, "saw", 0.4), tone(73.5, 0.45, 4, "sine", 0.5)), 0.28)))

# sfx_phase: war horn swell (fifth)
x = t(1.6)
swell = np.minimum(1.0, x / 0.25) * env_exp(np.maximum(0, x - 0.9), 3)
horn = (tone(220, 1.6, 0.0001, "saw", 1.0, vib=0.006) + tone(330, 1.6, 0.0001, "saw", 0.6, vib=0.006)) * swell * 0.35
save_wav("sfx_phase", horn)

# sfx_cannon: deep boom
save_wav("sfx_cannon", mix(noise(0.55, 7, 0.9, low=0.25), tone(60, 0.45, 8, "sine", 0.9), tone(45, 0.55, 6, "sine", 0.6)))

# sfx_win: cheerful rising fanfare
seq = [523.25, 659.25, 783.99, 1046.5, 1318.5]
out = np.zeros(0)
for f in seq:
    out = np.concatenate([out, tone(f, 0.14, 4, "square", 0.26)])
chord = mix(tone(1046.5, 0.8, 3, "square", 0.2), tone(1318.5, 0.8, 3, "sine", 0.18), tone(1568, 0.8, 3, "sine", 0.15))
save_wav("sfx_win", np.concatenate([out, chord]))

# sfx_lose: gentle descending, soft, not tragic
seq = [392, 349.23, 329.63, 261.63]
out = np.zeros(0)
for f in seq:
    out = np.concatenate([out, tone(f, 0.3, 4, "tri", 0.3)])
save_wav("sfx_lose", out)

# bgm_main: 64s loopable cheerful market/workshop chiptune
bpm = 112
beat = 60.0 / bpm
bar = beat * 4
bars = int(round(64 / bar))          # whole number of bars -> seamless loop
total = bars * bar
N = int(SR * total)
bgm = np.zeros(N)

chords = [  # C  G  Am F  (I V vi IV), root freqs
    (130.81, 196.00, 261.63), (98.00, 196.00, 246.94),
    (110.00, 220.00, 261.63), (87.31, 174.61, 220.00),
]
melody = [  # scale degrees over 2 beats each, 0 = rest  (C major pentatonic-ish)
    523.25, 659.25, 783.99, 659.25, 587.33, 659.25, 523.25, 0,
    659.25, 783.99, 880.00, 783.99, 659.25, 587.33, 523.25, 0,
    440.00, 523.25, 587.33, 659.25, 783.99, 659.25, 587.33, 523.25,
    587.33, 659.25, 587.33, 523.25, 440.00, 392.00, 440.00, 0,
]
mel_notes = len(melody)

def place(track, sig, start):
    i0 = int(SR * start)
    i1 = min(N, i0 + len(sig))
    if i1 > i0:
        track[i0:i1] += sig[:i1 - i0]

for b in range(bars):
    ch = chords[b % 4]
    bt = b * bar
    # bass on beats
    for beat_i in range(4):
        place(bgm, tone(ch[0], beat * 0.9, 4, "tri", 0.20), bt + beat_i * beat)
    # soft pad on beat 1
    pad = (tone(ch[1], bar, 1.2, "sine", 0.06) + tone(ch[2], bar, 1.2, "sine", 0.05))
    place(bgm, pad, bt)
    # hat tick on off-beats
    for beat_i in range(4):
        place(bgm, noise(0.03, 80, 0.08), bt + beat_i * beat + beat / 2)
# melody: 32 half-beats = 4 bars pattern, repeat
for b in range(bars):
    for i in range(mel_notes):
        f = melody[i]
        if f > 0:
            start = (b % 4) * 0 + b * bar + i * (beat / 2)
            if start < total:
                place(bgm, tone(f, beat * 0.45, 5, "square", 0.10), start)
                place(bgm, tone(f * 2, beat * 0.4, 6, "sine", 0.04), start)

bgm = bgm / max(1e-9, np.max(np.abs(bgm))) * 0.75
# tiny crossfade of head into tail region for smooth loop
fade = int(SR * 0.02)
bgm[:fade] = bgm[:fade] * np.linspace(0, 1, fade) + bgm[-fade:] * np.linspace(1, 0, fade)
save_wav("bgm_main", bgm[:N - fade])

print("AUDIO_DONE")
