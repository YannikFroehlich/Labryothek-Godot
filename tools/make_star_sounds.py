"""Creates the sounds of the observatory: Balthasar's clockwork and the falling star.
Pure standard library. Usage: python make_star_sounds.py <Labryothek/Sounds folder>"""
import math, os, random, struct, sys, wave

RATE = 44100
folder = sys.argv[1]
random.seed(29)


def write(name, samples, level):
    top = max(abs(s) for s in samples)
    w = wave.open(os.path.join(folder, name + ".wav"), "wb")
    w.setnchannels(1); w.setsampwidth(2); w.setframerate(RATE)
    w.writeframes(b"".join(struct.pack("<h", int(s / top * level * 32767)) for s in samples))
    w.close()
    with open(os.path.join(folder, name + ".wav.import"), "w", newline="\n") as f:
        f.write('[remap]\n\nimporter="keep"\n')


def silence(seconds):
    return [0.0] * int(seconds * RATE)


def ring(x, at, partials, loud=1.0, noise=0.4):
    """Something of metal is struck: (Hz, how loud, how fast it fades) each."""
    first = int(at * RATE)
    for hz, strong, fades in partials:
        phase = random.random() * math.tau
        for i in range(first, min(len(x), first + int(5 / fades * RATE))):
            t = (i - first) / RATE
            x[i] += loud * strong * math.exp(-fades * t) * math.sin(math.tau * hz * t + phase) * min(1, t * 4000)
    for i in range(first, min(len(x), first + int(0.012 * RATE))):
        x[i] += loud * noise * random.uniform(-1, 1) * math.exp(-(i - first) / RATE * 500)


def tick(x, at, loud=1.0, high=1.0):
    ring(x, at, ((3150 * high, 0.6, 190), (5230 * high, 0.4, 260), (1420 * high, 0.35, 150)), loud, 0.5)


# Four beats of the clockwork; loops
x = silence(1.0)
for i in range(4):
    tick(x, 0.02 + i * 0.25, 1 if i % 2 else 0.75, 1 if i % 2 else 0.82)
    tick(x, 0.065 + i * 0.25, 0.25, 1.4)
low = 0.0
for i in range(len(x)): # wheels that run in each other
    t = i / RATE
    low += (random.uniform(-1, 1) - low) * 0.12
    x[i] += 0.16 * low * (0.5 + 0.5 * math.sin(math.tau * 24 * t)) * min(1, t * 60, (1 - t) * 60)
write("brass_tick", x, 0.6)

x = silence(0.12)
tick(x, 0, 1, 0.8)
write("brass_click", x, 0.5)

# The tip of a pair of dividers on stone
for k in range(1, 4):
    x = silence(0.45)
    high = random.uniform(0.92, 1.1)
    ring(x, 0, ((1870 * high, 0.7, 26), (2963 * high, 0.45, 34), (4217 * high, 0.3, 45), (118, 0.9, 40)), 1, 0.7)
    ring(x, 0.05 + 0.01 * k, ((2410 * high, 0.25, 40),), 1, 0.2)
    write(f"brass_step{k}", x, 0.8)

# Everything in him stops at once
x = silence(0.9)
ring(x, 0, ((410, 0.8, 22), (930, 0.7, 14), (1610, 0.4, 18), (2730, 0.3, 25)), 1, 1)
ring(x, 0.045, ((620, 0.6, 18), (1240, 0.35, 16)), 0.6, 0.6)
write("brass_halt", x, 0.8)

# The spring is at an end: the ratchet races, slows down, and he sinks together
x, at, gap = silence(2.6), 0.0, 0.012
while at < 1.75:
    tick(x, at, 0.35 + 0.4 * random.random(), 1.15 - 0.4 * at)
    at, gap = at + gap, gap * 1.035
for i in range(int(1.8 * RATE)):
    t = i / RATE
    x[i] += 0.3 * math.sin(math.tau * (520 * t - 118 * t * t)) * (0.6 + 0.4 * math.sin(math.tau * 31 * t)) * min(1, t * 20) * (1 - t / 1.8)
for at, loud in ((1.78, 1), (1.9, 0.7), (1.97, 0.8), (2.1, 0.4)):
    high = random.uniform(0.7, 1.2)
    ring(x, at, ((390 * high, 0.8, 16), (870 * high, 0.6, 15), (2150 * high, 0.4, 22), (90, 0.8, 25)), loud, 0.9)
write("brass_down", x, 0.85)

# And winds itself up again
x, at, gap = silence(1.7), 0.0, 0.13
while at < 1.45:
    tick(x, at, 0.6 + 0.3 * at, 0.7 + 0.35 * at)
    at, gap = at + gap, max(0.03, gap * 0.91)
write("brass_wind", x, 0.75)

# He has found somebody: two bells that do not belong together
x = silence(3.2)
for at, base, loud in ((0, 233, 1), (0.16, 329, 0.8)):
    ring(x, at, [(base * f + random.uniform(-1, 1), s, d) for f, s, d in ((0.5, 0.5, 1.1), (1, 0.8, 1.6), (1.19, 0.6, 1.9), (1.5, 0.35, 2.4), (2, 0.5, 2.8), (2.74, 0.4, 4), (3.76, 0.3, 6), (5.1, 0.22, 9))], loud, 1.2)
write("brass_spot", x, 0.9)

# A star falls: a glittering that sinks, and air
n = int(3.6 * RATE)
x, voices, band = [0.0] * n, [(random.uniform(0.7, 2.6), random.random(), random.uniform(3, 9)) for _ in range(14)], [0.0, 0.0]
phases = [random.random() for _ in voices]
for i in range(n):
    t = i / RATE
    shape = min(1, t / 0.35) * math.exp(-max(0, t - 0.5) * 1.15) * min(1, (3.6 - t) * 4)
    sinks = 2300 * math.exp(-0.42 * t)
    for v, (f, own, quick) in enumerate(voices):
        phases[v] += sinks * f / RATE
        x[i] += shape * 0.09 * math.sin(math.tau * phases[v]) * (0.55 + 0.45 * math.sin(math.tau * (quick * t + own)))
    band[0] += (random.uniform(-1, 1) - band[0]) * 0.22 * math.exp(-0.7 * t)
    band[1] += (band[0] - band[1]) * 0.05
    x[i] += shape * 0.9 * (band[0] - band[1])
write("star_fall", x, 0.6)
