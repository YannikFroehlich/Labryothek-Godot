"""Creates the sounds of the ghost in the Godot version: scream, jumpscare, cracking joints, steps, breath, heartbeat.
Pure standard library. Usage: python make_ghost_sounds.py <Labryothek/Sounds folder>"""
import math, os, random, struct, sys, wave

RATE = 44100
folder = sys.argv[1]
random.seed(13)


def write(name, samples, level):
    top = max(abs(s) for s in samples)
    w = wave.open(os.path.join(folder, name + ".wav"), "wb")
    w.setnchannels(1); w.setsampwidth(2); w.setframerate(RATE)
    w.writeframes(b"".join(struct.pack("<h", int(s / top * level * 32767)) for s in samples))
    w.close()


def noise(n):
    return [random.uniform(-1, 1) for _ in range(n)]


def resonate(x, freq, q):
    """Two-pole band-pass: lets a noise ring at a pitch (throat, bone, wood)."""
    w = 2 * math.pi * freq / RATE
    alpha = math.sin(w) / (2 * q)
    b, a1, a2 = alpha / (1 + alpha), -2 * math.cos(w) / (1 + alpha), (1 - alpha) / (1 + alpha)
    out, x1, x2, y1, y2 = [], 0, 0, 0, 0
    for s in x:
        y = b * (s - x2) - a1 * y1 - a2 * y2
        x1, x2, y1, y2 = s, x1, y, y1
        out.append(y)
    return out


def scream(seconds, pitch, voices, attack, rough):
    """Several torn voices at once. pitch(t) in Hz; rough = how much the voice rattles (vocal cords, not a flute)."""
    n = int(seconds * RATE)
    x = [0.0] * n
    for v in range(voices):
        phase, drift = random.random(), 0.0
        detune = 1 + (v - voices / 2) * 0.045
        for i in range(n):
            t = i / RATE
            drift += random.uniform(-1, 1) * 0.004 - drift * 0.002
            phase += pitch(t) * detune * (1 + drift) / RATE
            saw = 2 * (phase % 1) - 1
            rattle = 1 - rough * (0.5 + 0.5 * math.sin(2 * math.pi * (61 + 9 * v) * t + 3 * drift))
            x[i] += saw * rattle
    air = noise(n)
    raw = [s / voices + 0.45 * a for s, a in zip(x, air)]
    mouth = [resonate(raw, f, q) for f, q in ((850, 2.5), (1500, 3), (2900, 3), (4200, 2.5))] # a wide open throat
    out = []
    for i in range(n):
        t = i / RATE
        s = 0.25 * raw[i] + 1.3 * mouth[0][i] + 1.2 * mouth[1][i] + 1.1 * mouth[2][i] + 0.6 * mouth[3][i]
        fade = min(1, t / attack) * min(1, (seconds - t) / (seconds * 0.4)) ** 1.5
        out.append(math.tanh(3.2 * s) * fade)
    return out


def echo(x, tail=0.7, wet=0.35):
    """The corridors answer."""
    x = x + [0.0] * int(tail * RATE)
    out = list(x)
    for ms, gain in ((43, 0.5), (71, 0.42), (113, 0.33), (167, 0.25), (239, 0.17), (331, 0.1)):
        d = int(ms * RATE / 1000)
        for i in range(d, len(x)):
            out[i] += wet * gain * 2 * x[i - d]
    return out


# It sees you: starts as a croak, tears upwards
write("ghost_scream", echo(scream(1.25, lambda t: 170 + 620 * min(1, t / 0.28) ** 2 - 210 * max(0, t - 0.6), 4, 0.05, 0.75)), 0.85)
# It has you: everything at once, no warning
hit = scream(1.2, lambda t: 760 + 160 * math.sin(2 * math.pi * 11 * t) - 180 * t, 6, 0.003, 0.6)
hit = [s + 0.9 * math.sin(2 * math.pi * 52 * i / RATE) * math.exp(-i / RATE * 4) for i, s in enumerate(hit)]
write("ghost_jumpscare", hit, 0.95)

# Joints: a few dry cracks in quick succession
for k in range(1, 5):
    n = int(0.28 * RATE)
    x = [0.0] * n
    for _ in range(random.randint(2, 5)):
        start, strength = int(random.uniform(0, 0.13) * RATE), random.uniform(0.4, 1)
        for i in range(int(0.004 * RATE)):
            x[start + i] += random.uniform(-1, 1) * strength
    a, b = resonate(x, random.uniform(900, 1500), 6), resonate(x, random.uniform(2200, 3400), 8)
    write(f"ghost_crack{k}", [0.4 * s + 2 * p + 1.6 * q for s, p, q in zip(x, a, b)], 0.7)

# Steps of something heavy: a thud on stone, the shelves rattle
for k in range(1, 4):
    n = int(0.4 * RATE)
    grit, rattle = resonate(noise(n), 320, 1.5), resonate(noise(n), random.uniform(1300, 1900), 7)
    base = random.uniform(48, 58)
    write(f"ghost_step{k}", [math.sin(2 * math.pi * base * (i / RATE) * (1 + 0.8 * math.exp(-i / RATE * 40))) * math.exp(-i / RATE * 13)
                             + 1.2 * grit[i] * math.exp(-i / RATE * 28)
                             + 0.5 * rattle[i] * math.exp(-i / RATE * 14) * (0.5 + 0.5 * math.sin(2 * math.pi * 31 * i / RATE))
                             for i in range(n)], 0.9)

# Breath while it hunts: a rattling wheeze in and out; loops (both ends silent)
n = int(1.6 * RATE)
air = noise(n)
low, high = resonate(air, 480, 2), resonate(air, 1700, 3)
breath = []
for i in range(n):
    t = i / RATE
    inwards = t < 0.7
    part = t / 0.7 if inwards else (t - 0.7) / 0.9
    shape = math.sin(math.pi * part) ** 1.3
    rattle = max(0, math.sin(2 * math.pi * (27 if inwards else 19) * t)) ** 3
    breath.append(shape * ((0.5 * low[i] + 1.4 * high[i]) if inwards else (1.6 * low[i] + 0.3 * high[i])) * (0.35 + rattle))
write("ghost_breath", breath, 0.6)

# Your own heart; loops
n = int(0.75 * RATE)
write("heartbeat", [sum(g * math.sin(2 * math.pi * 46 * (i / RATE - s)) * math.exp(-(i / RATE - s) * 16) for s, g in ((0, 1), (0.21, 0.65)) if i / RATE >= s)
                    * min(1, (n - i) / 400) for i in range(n)], 0.8)
