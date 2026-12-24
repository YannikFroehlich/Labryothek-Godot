"""Makes the music of the main menu, Labryothek/Sounds/menu_music.ogg: a slow waltz in D minor for celesta, harp, strings, a cello and a far choir.

Everything is calculated here, there are no recordings. Needs numpy (Blender's own Python has it) and ffmpeg:
  "C:/Program Files/Blender Foundation/Blender 5.3/5.3/python/bin/python.exe" tools/make_music.py

All of it is written into a ring: what rings on at the end is heard at the beginning, so it repeats without a seam.
"""
import os
import subprocess
import sys

import numpy as np

RATE, BEAT = 44100, 0.8  # seconds a quarter
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Labryothek", "Sounds", "menu_music.ogg")
rng = np.random.default_rng(5)
STEPS = {"C": 0, "D": 2, "E": 4, "F": 5, "G": 7, "A": 9, "B": 11}


def pitch(name):
    """'C#5' in Hz."""
    step = STEPS[name[0]] + name.count("#") - name.count("b")
    return 440 * 2 ** ((step + 12 * (int(name[-1]) + 1) - 69) / 12)


CHORDS = {  # bass, and the voices of the strings from low to high
    "Dm": ("D2", "A3 D4 F4"), "Bb": ("Bb1", "Bb3 D4 F4"), "Gm": ("G1", "Bb3 D4 G4"), "A": ("A1", "A3 C#4 E4"), "A7": ("A1", "G3 C#4 E4"),
    "Eb": ("Eb2", "Bb3 Eb4 G4"), "F": ("F2", "A3 C4 F4"), "C": ("C2", "G3 C4 E4"), "Dm/F": ("F2", "A3 D4 F4"), "Em7b5": ("E2", "Bb3 D4 G4"),
}
#        A: the celesta alone          A again, with the strings        B: the cello sings              A, all together                 a way back
BARS = ("Dm Bb Gm A Dm Bb Eb A7 " + "Dm Bb Gm A Dm/F Bb Em7b5 A7 " + "F C Gm Dm Bb Gm Eb A " + "Dm Bb Gm A Dm/F Bb A7 Dm " + "Bb Gm Dm Dm Eb Eb A A7").split()
# One bar after the other, in quarters
THEME = "D5:1.5 E5:.5 F5:1 | F5:2 D5:1 | G5:1.5 F5:.5 D5:1 | E5:2 C#5:1 | D5:1.5 E5:.5 F5:1 | Bb5:2 A5:1 |"
CELESTA = {
    0: THEME + " G5:1.5 F5:.5 Eb5:1 | E5:1 C#5:1 A4:1", 8: THEME + " G5:1 Bb5:1 D6:1 | C#6:2 A5:1",
    16: "-:3 | -:3 | -:3 | -:1 A5:1 F5:1 | -:3 | -:3 | -:1 Bb5:1 G5:1 | E6:1 C#6:1 A5:1",
    24: THEME + " G5:1.5 F5:.5 E5:1 | D5:3", 32: "-:1 F5:1 D5:1 | -:3 | -:1 A5:1 F5:1 | -:3 | -:1 G5:1 Eb5:1 | -:3 | -:1 E5:1 C#5:1 | A4:3",
}
CELLO = {
    16: "A3:2 C4:1 | E4:1.5 D4:.5 C4:1 | D4:2 Bb3:1 | A3:3 | D4:1.5 C4:.5 Bb3:1 | G3:1 Bb3:1 D4:1 | G4:2 Eb4:1 | C#4:2 E4:1",
    24: "F4:2 E4:1 | D4:3 | Bb3:2 D4:1 | C#4:2 E4:1 | A3:2 D4:1 | F4:2 D4:1 | C#4:1.5 D4:.5 E4:1 | D4:3", 32: "D3:3 | G3:3 | F3:2 E3:1 | D3:3",
}
LONG = int(len(BARS) * 3 * BEAT * RATE)


def notes(parts):
    for bar, text in parts.items():
        at = bar * 3.0
        for word in text.replace("|", " ").split():
            name, beats = word.split(":")
            if name != "-":
                yield at, float(beats), name
            at += float(beats)
        assert abs(at - round(at / 3) * 3) < 1e-6, f"part at bar {bar} does not fill its bars"


def curve(length, *points):
    """Straight lines between (second, height)."""
    return np.interp(np.arange(length) / RATE, *zip(*points))


def tone(hz, seconds, parts, shake=0.0, speed=5.2, drift=0.0):
    """parts: (times the pitch, loudness, seconds until it has faded to a third or None)."""
    t = np.arange(int(seconds * RATE)) / RATE
    bend = shake * np.clip(t / 0.7 - 0.35, 0, 1) * np.sin(2 * np.pi * speed * t + rng.uniform(0, 6)) + drift * np.sin(2 * np.pi * rng.uniform(0.1, 0.3) * t + rng.uniform(0, 6))
    phase = 2 * np.pi * np.cumsum(hz * (1 + bend)) / RATE
    return sum(loud * np.sin((times * phase + rng.uniform(0, 6)).astype(np.float32)) * (np.exp(-t / fade) if fade else 1) for times, loud, fade in parts if hz * times < 15000)


def celesta(hz, _):
    x = tone(hz, 5, [(1, 1, 1.5), (2, 0.16, 0.9), (4.02, 0.24, 0.35), (6.7, 0.06, 0.12), (10.1, 0.035, 0.05)])
    return x * curve(len(x), (0, 0), (0.003, 1), (4.5, 1), (5, 0))


def harp(hz, _):
    x = tone(hz, 4, [(n, 1 / n ** 1.6 * abs(np.sin(np.pi * n * 0.3)), 1.5 / n ** 0.7) for n in range(1, 13)])
    return x * curve(len(x), (0, 0), (0.004, 1), (3.5, 1), (4, 0))


def strings(hz, seconds, attack=0.9, release=1.3):
    """Six players who are never quite in tune with each other."""
    x = sum(tone(hz * 2 ** (cent / 1200), seconds + release, [(n, 1 / n * np.exp(-hz * n / 1300), None) for n in range(1, 17)], 0.0025, rng.uniform(4.6, 5.8), 0.0008) for cent in rng.uniform(-7, 7, 6)) / 3
    return x * curve(len(x), (0, 0), (attack, 1), (seconds, 0.85), (seconds + release, 0)) ** 1.5


def cello(hz, seconds):
    # What the body of the instrument carries
    body = lambda f: 0.25 + np.exp(-((f - 240) / 130) ** 2) + 0.8 * np.exp(-((f - 480) / 200) ** 2) + 0.45 * np.exp(-((f - 1300) / 500) ** 2)
    x = tone(hz, seconds + 0.35, [(n, body(hz * n) / n ** 1.05, None) for n in range(1, 24)], 0.0055, 5.4, 0.0006)
    return x * curve(len(x), (0, 0), (0.14, 0.8), (min(0.5, seconds * 0.6), 1), (seconds, 0.75), (seconds + 0.35, 0)) ** 1.3


def choir(hz, seconds):
    """Voices on a dark 'oo' to 'ah'."""
    form = lambda f: np.exp(-((f - 420) / 140) ** 2) + 0.45 * np.exp(-((f - 900) / 180) ** 2) + 0.08 * np.exp(-((f - 2600) / 350) ** 2)
    x = sum(tone(hz * 2 ** (cent / 1200), seconds + 1.6, [(n, form(hz * n) / n ** 0.4, None) for n in range(1, 14)], 0.005, rng.uniform(4.4, 5.6), 0.002) for cent in rng.uniform(-11, 11, 5)) / 2.5
    return x * curve(len(x), (0, 0), (1.2, 1), (seconds, 0.9), (seconds + 1.6, 0)) ** 1.5


def make():
    dry, wet = np.zeros((LONG, 2)), np.zeros((LONG, 2))

    def put(sound, beat, loud, side=0.0, far=0.5):
        """side: -1 left to 1 right; far: how much of it is room."""
        at = (int(beat * BEAT * RATE) + np.arange(len(sound))) % LONG
        both = loud * sound[:, None] * np.sqrt([(1 - side) / 2, (1 + side) / 2])
        dry[at] += both * (1 - far)
        wet[at] += both * far

    hand = lambda width=0.012: rng.normal(0, width) / BEAT  # nobody plays like a clock
    for at, beats, name in notes(CELESTA):
        soft = 0.8 if at < 24 else 1
        put(celesta(pitch(name), beats), at + hand(), 0.17 * soft * rng.uniform(0.85, 1.05), 0.2, 0.45)
        put(celesta(2 * pitch(name), beats), at + hand(), (0.09 if 72 <= at < 96 else 0.045) * soft, 0.35, 0.5)  # its light an octave higher
    for at, beats, name in notes(CELLO):
        put(cello(pitch(name), beats * BEAT), at + hand(), 0.15 if at < 72 else 0.095, -0.3, 0.42)

    for bar, chord in enumerate(BARS):
        bass, voices = CHORDS[chord]
        voices, at = voices.split(), bar * 3
        part = bar // 8
        # Harp: the bass, then up and down through the chord
        up = [bass, voices[0], voices[1], voices[2], voices[1], voices[0]] if part in (1, 2, 3) else [bass, voices[0], voices[2]]
        for i, name in enumerate(up):
            put(harp(pitch(name), 0), at + i * 3 / len(up) + hand(), (0.2 if i == 0 else 0.105) * rng.uniform(0.85, 1.1), -0.45 + 0.12 * i, 0.4)
        # Strings: they come in with the second part and swell to the fourth
        loud = (0.012, 0.034, 0.036, 0.05, 0.026)[part]
        for i, name in enumerate(voices):
            put(strings(pitch(name), 3 * BEAT), at - 0.3, loud, (-0.5, 0.0, 0.5)[i], 0.55)
        put(strings(2 * pitch(bass), 3 * BEAT), at - 0.3, loud * 1.35, 0.3, 0.45)
        if part in (2, 3) or bar >= 36:
            for i, name in enumerate(voices[1:]):
                put(choir(pitch(name) * (2 if part == 3 and i else 1), 3 * BEAT), at - 0.6, 0.03 if part == 3 else 0.024, (-0.6, 0.6)[i], 0.8)
        if part == 3 and bar % 2 == 0: # a drum far away
            t = np.arange(int(1.6 * RATE)) / RATE
            put(np.sin(2 * np.pi * (52 * t + 1.1 * (1 - np.exp(-t * 28)))) * np.exp(-t * 3.2) * np.minimum(1, t * 300), at, 0.2, 0, 0.6)

    # The hall: noise that fades, its high notes first
    t = np.arange(int(4.5 * RATE)) / RATE
    hall = np.zeros((LONG, 2))
    for low, high, fade in ((90, 500, 0.75), (500, 2000, 0.62), (2000, 7000, 0.33)):
        noise = np.fft.rfft(rng.normal(size=(len(t), 2)), axis=0)
        f = np.fft.rfftfreq(len(t), 1 / RATE)[:, None]
        noise[(f[:, 0] < low) | (f[:, 0] >= high)] = 0
        hall[:len(t)] += np.fft.irfft(noise, len(t), axis=0) * np.exp(-t / fade)[:, None]
    hall[:len(t)] *= np.clip(t / 0.03, 0, 1)[:, None]
    hall /= np.sqrt((hall ** 2).sum(0))
    ring = lambda x, y: np.fft.irfft(np.fft.rfft(x, axis=0) * np.fft.rfft(y, axis=0), LONG, axis=0)
    return dry + 0.85 * ring(wet, np.roll(hall, int(0.02 * RATE), 0))


if __name__ == "__main__":
    music = make()
    music *= 0.7 / np.abs(music).max()
    jump, usual = np.abs(music[0] - music[-1]).max(), np.abs(np.diff(music, axis=0)).max()
    assert jump <= usual, "it clicks where it repeats"
    subprocess.run([os.environ.get("FFMPEG", "ffmpeg"), "-v", "error", "-y", "-f", "f32le", "-ar", str(RATE), "-ac", "2", "-i", "-", "-c:a", "libvorbis", "-q:a", "5", sys.argv[1] if len(sys.argv) > 1 else OUT], input=music.astype("<f4").tobytes(), check=True)
    print(f"{LONG / RATE:.1f} s, seam {jump:.4f} (largest step {usual:.4f})")
