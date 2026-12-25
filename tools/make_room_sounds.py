"""Creates all sounds of the game except those of the ghost (make_ghost_sounds.py): menu, steps, doors, keys,
the room itself and the golden book. All of them stand in the same empty hall and none of them is friendly.
The steps and the key in the lock are recordings (footsteps/, lock/), reworked; everything else is made from nothing.
Pure standard library. Usage: python make_room_sounds.py <Labryothek/Sounds folder>"""
import math, os, random, struct, sys, wave
from multiprocessing import Pool

RATE = 44100
TAU = 2 * math.pi


def write(name, channels, loudness, rate=RATE):
    """loudness: of the loudest 50 ms in dB, so the sounds fit together whatever their shape."""
    k = rate // 20
    loudest = max(math.sqrt(sum(s * s for s in c[i:i + k]) / k) for c in channels for i in range(0, max(1, len(c) - k), k // 2))
    peak = max(abs(s) for c in channels for s in c)
    gain = min(10 ** (loudness / 20) / loudest, 0.95 / peak)
    w = wave.open(os.path.join(sys.argv[1], name + ".wav"), "wb")
    w.setnchannels(len(channels)); w.setsampwidth(2); w.setframerate(rate)
    w.writeframes(b"".join(struct.pack("<h", int(s * gain * 32767)) for frame in zip(*channels) for s in frame))
    w.close()


def silence(seconds, rate=RATE):
    return [0.0] * int(seconds * rate)


def resonate(x, freq, q, rate=RATE):
    """Two-pole band-pass: lets a noise ring at a pitch."""
    w = TAU * freq / rate
    alpha = math.sin(w) / (2 * q)
    b, a1, a2 = alpha / (1 + alpha), -2 * math.cos(w) / (1 + alpha), (1 - alpha) / (1 + alpha)
    out, x1, x2, y1, y2 = [], 0, 0, 0, 0
    for s in x:
        y = b * (s - x2) - a1 * y1 - a2 * y2
        x1, x2, y1, y2 = s, x1, y, y1
        out.append(y)
    return out


def ring(x, start, tones, gain=1.0, attack=0.0008, rate=RATE):
    """Something is struck: adds tones of (frequency, strength, decay per second)."""
    first = int(start * rate)
    for f, g, d in tones:
        for i in range(min(len(x) - first, int(7 / d * rate))):
            t = i / rate
            x[first + i] += gain * g * min(1, t / attack) * math.exp(-d * t) * math.sin(TAU * f * t)


def rustle(x, start, seconds, freq, q, gain, sharp=1.0, rate=RATE):
    """Paper, cloth, grit: a breath of coloured noise. sharp > 1: louder at its beginning."""
    n, first = int(seconds * rate), int(start * rate)
    for i, s in enumerate(resonate([random.uniform(-1, 1) for _ in range(n)], freq, q, rate)):
        if first + i < len(x):
            x[first + i] += gain * s * math.sin(math.pi * (i / n) ** (1 / sharp)) ** 2


def creak(x, start, seconds, slow, fast, gain, body=(410, 770, 1330, 2300), rate=RATE):
    """Dry wood that sticks and slips: single jerks, faster in the middle, ringing in the boards."""
    n = int(seconds * rate)
    jerks, t = [0.0] * n, 0.0
    while t < seconds:
        i = int(t * rate)
        swell = math.sin(math.pi * t / seconds)
        strength, width = swell ** 0.7 * random.uniform(0.5, 1), int(0.0013 * rate) # a soft push, not a click
        for k in range(min(width, n - i)):
            jerks[i + k] += strength * math.sin(math.pi * k / width) * 2 / width
        t += random.uniform(0.8, 1.2) / (slow + (fast - slow) * swell)
    first = int(start * rate)
    for f, q, g in zip(body, (9, 11, 13, 10), (1, 0.9, 0.7, 0.35)):
        for i, s in enumerate(resonate(jerks, f * random.uniform(0.95, 1.05), q, rate)):
            if first + i < len(x):
                x[first + i] += gain * 60 * g * s


def hall(x, wet, seconds, spread=0, rate=RATE):
    """The room around it: Schroeder's reverb, dull like wood and books. spread: another one for the other ear."""
    total = [0.0] * len(x)
    for ms in (29.7, 37.1, 41.1, 43.7):
        size = int((ms + spread) * rate / 1000)
        back, line, at, dull = 10 ** (-3 * ms / 1000 / seconds), [0.0] * size, 0, 0.0
        for i, s in enumerate(x):
            y = line[at]
            dull += 0.35 * (y - dull)
            line[at] = s + dull * back
            at = (at + 1) % size
            total[i] += y / 4
    for ms in (5.0, 1.7):
        size = int(ms * rate / 1000)
        line, at = [0.0] * size, 0
        for i, s in enumerate(total):
            y = line[at] - 0.6 * s
            line[at] = s + 0.6 * y
            total[i] = y
            at = (at + 1) % size
    n = len(x)
    return [(s + wet * r) * min(1, (n - i) / (0.05 * rate)) for i, (s, r) in enumerate(zip(x, total))]


def moan(x, start, seconds, low, high, gain, rate=RATE):
    """Somebody far away, or only the wind: a voice that rises and sinks, without words."""
    n, first, phase = int(seconds * rate), int(start * rate), 0.0
    for i in range(min(n, len(x) - first)):
        t = i / n
        f = low + (high - low) * math.sin(math.pi * t ** 0.8) + 2.5 * math.sin(TAU * 4.3 * i / rate) * t
        phase += f / rate
        y = sum(math.sin(TAU * k * phase) / k * (math.exp(-((k * f - 480) / 190) ** 2) + 0.5 * math.exp(-((k * f - 880) / 160) ** 2) + 0.12) for k in range(1, 9))
        x[first + i] += gain * y * math.sin(math.pi * t) ** 1.5


def whisper(x, start, seconds, gain, rate=RATE):
    """Words nobody can make out."""
    t = start
    while t < start + seconds:
        long = random.uniform(0.07, 0.2)
        rustle(x, t, long, random.choice((1300, 1900, 2700, 3900)), 2.2, gain * random.uniform(0.4, 1), 1.4, rate)
        t += long * random.uniform(0.7, 1.5)


def tape(x, depth, pace):
    """An old mechanism that does not run evenly."""
    out, at, i = [], 0.0, 0
    while at < len(x) - 2:
        k = int(at)
        out.append(x[k] + (x[k + 1] - x[k]) * (at - k))
        at += 1 + depth * (0.6 * math.sin(TAU * pace * i / RATE) + 0.4 * math.sin(TAU * pace * 2.7 * i / RATE + 1))
        i += 1
    return out + [0.0] * max(0, len(x) - len(out))


def menu():
    random.seed(4)
    x = silence(0.5) # hovering: something breathes over the page, a dull tap
    rustle(x, 0, 0.13, 1100, 0.8, 0.7)
    ring(x, 0.03, ((131, 0.7, 30), (223, 0.35, 45), (469, 0.08, 80)), attack=0.002)
    write("menu_hover", [hall(x, 0.35, 0.6)], -20)
    x = silence(1.6) # picking: a heavy book falls shut in an empty hall, two tones that do not belong together stay behind
    rustle(x, 0, 0.1, 700, 0.7, 0.9, 2)
    ring(x, 0.012, ((61, 1.2, 14), (113, 0.8, 22), (239, 0.35, 42)), attack=0.002)
    ring(x, 0.05, ((1170, 0.1, 80), (1890, 0.06, 110)))
    ring(x, 0.03, ((220, 0.05, 3.5), (233.1, 0.05, 3.2)), attack=0.12)
    write("menu_click", [hall(x, 0.6, 1.3)], -17)


def recorded(name):
    """A real sound, from the moment it begins."""
    w = wave.open(os.path.join(os.path.dirname(os.path.abspath(__file__)), name + ".wav"))
    x = [s / 32768 for s in struct.unpack(f"<{w.getnframes()}h", w.readframes(w.getnframes()))]
    top = max(abs(s) for s in x)
    return x[max(0, next(i for i, s in enumerate(x) if abs(s) > 0.05 * top) - 200):]


def steps():
    """Real shoes, made softer. Invented steps do not work here: noise that starts at once sounds like a shot,
    tones sound like knocking on wood."""
    random.seed(21)
    shoes = [recorded(f"footsteps/footstep{k}") for k in (1, 2, 3)]
    # speed of the tape (lower = heavier), highest frequency, seconds to fade in, loudness
    for gait, speed, dull, soft, loudness in (("walk", 0.88, 1800, 0.006, -26), ("run", 0.98, 2600, 0.004, -23), ("sneak", 0.78, 700, 0.03, -35)):
        for k in range(1, 6):
            shoe, pace = shoes[k % 3], speed * random.uniform(0.94, 1.06)
            x = [shoe[int(i)] + (shoe[int(i) + 1] - shoe[int(i)]) * (i % 1) for i in (j * pace for j in range(int((len(shoe) - 2) / pace)))]
            a = 1 - math.exp(-TAU * dull / RATE)
            for _ in range(2):
                y = 0.0
                for i, s in enumerate(x):
                    y += a * (s - y)
                    x[i] = y
            x = [s * min(1, i / (soft * RATE)) for i, s in enumerate(x)] + silence(0.4)
            write(f"step_{gait}{k}", [hall(x, 0.24, 0.8)], loudness)

    x = silence(1.3) # a shoulder against a bookcase: the boards boom, a few books knock together
    ring(x, 0.002, ((61, 1, 15), (118, 0.8, 20), (203, 0.5, 28), (347, 0.25, 40)), attack=0.002)
    rustle(x, 0, 0.1, 500, 0.7, 0.8, 2)
    for t in (0.09, 0.14, 0.23, 0.29):
        ring(x, t + random.uniform(-0.01, 0.01), ((random.uniform(260, 420), 0.25, 55), (random.uniform(700, 1000), 0.12, 90)), random.uniform(0.5, 1))
    write("bump", [hall(x, 0.8, 1.2)], -13)


def doors():
    random.seed(8)
    iron = ((1130, 0.45, 45), (1790, 0.4, 60), (3040, 0.25, 85), (4730, 0.12, 120))
    # The weight of both lies above 150 Hz: small speakers play nothing below, and the door seemed to be silent
    # A real key in the lock of a wooden door (invented ones only click): in, turned from 0.3 s, the bolt at 0.68 and 0.79 s, see Locks.cs.
    # Recorded at 48000 Hz and played at 44100: a little slower and deeper, the lock of a larger door
    x = [s * (1 + 0.8 * max(0, 1 - i / (0.6 * RATE))) for i, s in enumerate(recorded("lock/key_turn"))] # going in is quieter than the bolt
    top = max(abs(s) for s in x)
    x = [math.tanh(3.5 * s / top) for s in x] # rounds off the short peaks: they would keep everything else quiet
    fade = int(0.15 * RATE)
    x = [s * min(1, (len(x) - i) / fade) for i, s in enumerate(x)] + silence(1.2)
    write("door_unlock", [hall(x, 0.3, 1.2)], -10)

    x = silence(3.4) # the latch gives way; the heavy door groans on dry hinges while it swings (1 s) and knocks against the wall
    ring(x, 0.002, iron, 0.7)
    ring(x, 0.004, ((172, 0.8, 24), (335, 0.7, 32), (610, 0.4, 45)), 0.8, 0.0015)
    creak(x, 0.04, 1.1, 10, 58, 3, (330, 620, 1130, 1950))
    creak(x, 0.2, 0.85, 6, 24, 1.6, (210, 400, 740, 1250))
    moan(x, 0.15, 1.3, 98, 140, 0.15)
    rustle(x, 0, 1.1, 420, 0.7, 0.6)
    ring(x, 1.0, ((71, 0.35, 12), (146, 0.8, 18), (263, 0.6, 26), (440, 0.3, 36)), 0.9, 0.002)
    write("door_open", [hall(x, 0.65, 1.7)], -13)

    x = silence(2.6) # locked: the handle rattles. Then something knocks back from the other side
    for t, g in ((0.01, 0.8), (0.1, 0.55), (0.23, 1), (0.31, 0.6)):
        ring(x, t, iron, 0.4 * g)
        ring(x, t + 0.004, ((117, 0.7, 30), (221, 0.5, 40), (431, 0.25, 60)), g, 0.0015)
    for t, g in ((1.05, 0.5), (1.38, 0.62)):
        ring(x, t, ((68, 1, 17), (127, 0.7, 25), (241, 0.2, 40)), g, 0.004)
    write("door_locked", [hall(x, 0.7, 1.3)], -15)

    x = silence(2.2) # the wardrobe opens: dry hinges, then old coats
    creak(x, 0, 0.62, 13, 52, 1.2, (380, 690, 1240, 2150))
    rustle(x, 0.45, 0.7, 1100, 0.6, 0.45)
    write("wardrobe_open", [hall(x, 0.5, 0.9)], -16)

    x = silence(2.4) # pulled shut softly; in the dark somebody breathes in and holds it
    creak(x, 0, 0.38, 17, 44, 0.7, (380, 690, 1240, 2150))
    ring(x, 0.43, ((71, 1.1, 17), (136, 0.8, 27), (301, 0.3, 45)), 0.9, 0.002)
    ring(x, 0.45, iron, 0.1)
    rustle(x, 0.85, 0.75, 1500, 1.1, 0.5, 0.6)
    write("wardrobe_close", [hall(x, 0.45, 0.8)], -16)

    x = silence(3.2) # an old key is picked up: it jingles, and a cold tone hangs in the air
    for t, g in ((0.005, 0.7), (0.07, 0.5), (0.12, 0.9), (0.21, 0.45), (0.3, 0.6)):
        shift = random.uniform(0.8, 0.86)
        ring(x, t, [(f * shift, a, d) for f, a, d in ((1420, 0.35, 16), (2310, 0.45, 12), (3480, 0.3, 15), (4870, 0.14, 22))], g)
    ring(x, 0.25, ((440, 0.3, 1.9), (466.2, 0.26, 1.8), (659.3, 0.16, 2.2), (932.3, 0.08, 2.6)), 1, 0.35)
    whisper(x, 0.7, 0.8, 0.5)
    write("key_found", [hall(x, 0.8, 2.2)], -16)


def torch():
    """The torch goes out, and a lighter brings it back."""
    random.seed(52)
    x = silence(2.4) # the flame sinks with a flutter, the ember hisses, somebody sighs
    for k in range(4):
        rustle(x, 0.09 * k, 0.12, 300 + 40 * k, 0.8, 0.9 - 0.15 * k, 2)
    rustle(x, 0.32, 1.1, 4200, 0.7, 0.5, 2.5)
    rustle(x, 0.36, 1.5, 1900, 0.9, 0.3, 2)
    moan(x, 0.5, 1.5, 74, 92, 0.12)
    write("torch_out", [hall(x, 0.6, 1.6)], -18)
    x = silence(3.4) # picked up, the lid, the wheel scratches twice, then the torch takes hold (at 1.85 s, see Torch.cs)
    for t, g in ((0.42, 0.3), (0.82, 0.45), (2.3, 0.35)):
        ring(x, t, ((2350, 0.4, 70), (3720, 0.3, 90), (5200, 0.12, 120)), g)
    for t in (1.02, 1.35):
        rustle(x, t, 0.06, 5200, 1.2, 1.3, 1.6)
    rustle(x, 1.4, 0.5, 700, 0.6, 0.25, 1.5) # the small flame
    rustle(x, 1.85, 0.75, 260, 0.6, 2.2, 2.2)
    rustle(x, 1.87, 0.6, 900, 0.6, 0.8, 2)
    for _ in range(14): # crackling
        rustle(x, random.uniform(1.95, 2.9), 0.012, random.uniform(1500, 3500), 1.5, random.uniform(0.3, 0.9))
    write("torch_light", [hall(x, 0.4, 1)], -17)


def room():
    """The library at night, loops: a deep drone that rubs against itself, wood that works, and things far away that should not be there."""
    random.seed(77)
    rate, seconds, fade = 22050, 64, 4
    n = (seconds + fade) * rate
    events = [0.0] * n
    for t in (4.2, 21.7, 38.1, 55.3):
        creak(events, t, random.uniform(0.7, 1.4), 5, random.uniform(13, 26), 0.32, (170, 320, 560, 930), rate)
    for t, g in ((9.6, 0.2), (10.5, 0.2), (11.4, 0.22), (12.3, 0.24), (13.2, 0.27)): # slow steps on the floor above; they stop
        ring(events, t, ((52, 1, 12), (97, 0.6, 18), (181, 0.15, 30)), g, 0.006, rate)
    for t, seconds_, low, high, g in ((16.5, 3.4, 105, 151, 0.075), (33.0, 4.2, 82, 112, 0.09), (59.0, 3.6, 121, 163, 0.06)):
        moan(events, t, seconds_, low, high, g, rate)
    for t in (26.4, 48.6):
        whisper(events, t, 2.2, 0.26, rate)
    for t, f in ((43.0, 659.3), (43.75, 622.3), (44.6, 493.9), (45.9, 466.2)): # somebody plays a music box, several rooms away
        ring(events, t, ((f, 1, 2.6), (f * 2.76, 0.15, 7)), 0.02, 0.004, rate)
    ring(events, 52.0, ((73, 1, 14), (141, 0.6, 20), (260, 0.2, 32)), 0.4, 0.004, rate) # a book falls
    ears = []
    for ear in (0, 1):
        air = [random.uniform(-1, 1) for _ in range(n)]
        low, wind = resonate(air, 80, 0.8, rate), resonate(air, 290, 2.4, rate)
        far = hall(events, 2.6, 3.4, 3 * ear, rate)
        x = []
        for i in range(n):
            t = i / rate
            gust = 0.5 + 0.5 * math.sin(TAU * t / 13.3 + ear * 0.7) * math.sin(TAU * t / 7.9)
            drone = (0.06 * math.sin(TAU * 41.2 * t) + 0.05 * math.sin(TAU * 43.6 * t) + 0.035 * math.sin(TAU * (58.3 + 0.12 * ear) * t) * (0.6 + 0.4 * math.sin(TAU * t / 11))
                     + 0.012 * math.sin(TAU * (116.5 + 0.2 * ear) * t) * (0.5 + 0.5 * math.sin(TAU * t / 17)) + 0.01 * math.sin(TAU * 123.5 * t) * (0.5 + 0.5 * math.sin(TAU * t / 23)))
            x.append(0.7 * low[i] + 0.4 * wind[i] * gust + drone + far[i])
        # The end runs on into the beginning
        size, over = seconds * rate, fade * rate
        ears.append([x[i] * math.sin(math.pi / 2 * i / over) + x[size + i] * math.cos(math.pi / 2 * i / over) if i < over else x[i] for i in range(size)])
    write("room", ears, -16, rate)


def books():
    """A book moves on its shelf by itself, and hits the stone floor."""
    random.seed(31)
    x = silence(1.1)
    for k in range(5): # leather over wood, in jerks
        rustle(x, 0.02 + 0.13 * k, 0.12, random.choice((520, 640, 760)), 1.3, 0.5 + 0.12 * k, 1.6)
    creak(x, 0.05, 0.6, 7, 21, 0.35, (260, 480, 830, 1400))
    write("book_slide", [hall(x, 0.4, 0.8)], -24)
    for k in (1, 2, 3):
        x = silence(1.8)
        low = random.uniform(0.9, 1.12)
        ring(x, 0.01, [(f * low, a, d) for f, a, d in ((74, 1.2, 20), (131, 0.9, 28), (262, 0.35, 45), (517, 0.12, 70))], 1, 0.002)
        rustle(x, 0.005, 0.09, 1500, 0.7, 1.2, 3) # the cover claps
        ring(x, 0.17, [(f * low, a, d) for f, a, d in ((92, 0.5, 30), (171, 0.35, 40))], 0.7, 0.002)
        for i in range(4): # pages settle
            rustle(x, 0.12 + 0.07 * i, 0.1, random.uniform(2200, 3800), 1.1, 0.3 / (1 + i), 1.5)
        write(f"book_fall{k}", [hall(x, 0.7, 1.4)], -16)


def shelf():
    """Somewhere a bookcase grinds over the stone floor, all by itself, and stands still with a thump."""
    random.seed(77)
    x = silence(3.4)
    rustle(x, 0, 1.9, 95, 0.9, 5)
    rustle(x, 0.05, 1.8, 240, 1.2, 2.2)
    for k in range(9): # it catches on the joints of the slabs
        rustle(x, 0.1 + 0.19 * k + random.uniform(0, 0.06), 0.16, random.uniform(150, 420), 2, random.uniform(1.2, 2.4), 2)
    creak(x, 0.1, 1.7, 6, 17, 0.8, (190, 330, 610, 1050))
    ring(x, 1.95, ((47, 1.6, 9), (83, 1.1, 14), (151, 0.6, 24), (290, 0.2, 40)), 1.3, 0.003)
    for i in range(3): # the books settle
        ring(x, 2.05 + 0.09 * i, ((170 + 40 * i, 0.3, 40), (390, 0.1, 60)), 0.7, 0.002)
    write("shelf_move", [hall(x, 0.8, 1.6)], -12)


def realms():
    """The parts of the house: feet in shallow water, drops that fall into it, and the loose boards in the attic."""
    random.seed(404)
    for k in (1, 2, 3):
        x = silence(0.9) # the foot goes in, water runs off it
        rustle(x, 0.0, 0.16, random.uniform(380, 520), 0.8, 1.6, 2)
        rustle(x, 0.05, 0.4, random.uniform(1100, 1500), 1.0, 0.7, 2.5)
        for i in range(9):
            f = random.uniform(500, 1500)
            ring(x, 0.06 + random.uniform(0, 0.35), ((f, 0.12, 45), (f * 1.5, 0.05, 60)), 1, 0.004)
        write(f"splash{k}", [hall(x, 0.5, 1.4)], -25)
        x, f = silence(1.6), random.uniform(700, 1050)
        for i in range(int(0.12 * RATE)): # a bubble: its pitch rises
            t = i / RATE
            x[i] += math.exp(-32 * t) * min(1, t / 0.002) * math.sin(TAU * f * (t + 2.6 * t * t))
        write(f"drip{k}", [hall(x, 1.0, 2.6)], -30)
        x = silence(1.5)
        creak(x, 0.0, random.uniform(0.5, 0.8), 14, random.uniform(38, 55), 1, (320, 590, 1010, 1900))
        ring(x, 0.01, ((96, 0.5, 26), (171, 0.3, 34)), 1, 0.003)
        creak(x, random.uniform(0.75, 0.9), 0.3, 20, 34, 0.35, (380, 700, 1240, 2100))
        write(f"creak{k}", [hall(x, 0.5, 1.1)], -15)


def bells(x, start, freq, gain, decay=2.4):
    """Glass: a soft strike with the out-of-tune overtones of a small bell."""
    ring(x, start, ((freq, 1, decay), (freq * 1.003, 0.5, decay), (freq * 2.01, 0.3, decay * 2), (freq * 2.76, 0.22, decay * 3), (freq * 5.4, 0.07, decay * 6)), gain, 0.004)


def book():
    random.seed(5)
    # The hum, loops: a choir without words that never finds its chord. All of it fits a whole number of times into the loop
    seconds = 8
    n = seconds * RATE
    voices = [(55, 0.8, 1), (110, 1, 1), (110.25, 0.8, 2), (130.875, 0.55, 3), (155.5, 0.4, 2), (155.75, 0.35, 1), (220, 0.35, 2), (233.125, 0.22, 3), (261.625, 0.2, 1), (311.125, 0.12, 2), (466.25, 0.06, 3), (880.25, 0.03, 5), (932.375, 0.025, 7)]
    x = [0.0] * n
    for f, g, swell in voices:
        turn = random.random()
        for i in range(n):
            t = i / RATE
            x[i] += g * math.sin(TAU * f * t + 0.6 * math.sin(TAU * t)) * (0.5 + 0.5 * math.sin(TAU * (swell * t / seconds + turn)))
    write("goal_hum", [x], -14)

    # Found: the hall draws its breath, a blow from below, glass bells fall down in steps that lead nowhere
    x = silence(4.6)
    rustle(x, 0, 0.75, 800, 0.6, 5, 0.45)
    ring(x, 0.5, ((36.7, 1.2, 1.7), (55, 0.9, 2), (77.8, 0.6, 2.4), (110, 0.35, 3)), 1.2, 0.02)
    for k, f in enumerate((1760, 1480, 1244.5, 1046.5, 880, 740, 622.3, 523.3)):
        bells(x, 0.5 + 0.12 * k, f, 0.24 - 0.012 * k, 2)
    for low, high, g in ((108, 131, 0.35), (151, 157, 0.3), (212, 224, 0.2)):
        moan(x, 0.5, 3, low, high, g)
    whisper(x, 1.7, 1.6, 0.9)
    write("goal_found", [hall(x, 0.9, 3, 3 * ear) for ear in (0, 1)], -12)

    # Victory: you are out, but the music box in there plays on. A waltz in a minor key that runs down, its last tone is wrong
    x = silence(10.5)
    t, beat = 0.15, 0.3
    tune = (880, 1046.5, 1318.5, 1244.5, 1318.5, 1046.5, 987.8, 830.6, 659.3, 880, 0, 622.3)
    for k, f in enumerate(tune):
        if f:
            bells(x, t, f * random.uniform(0.994, 1.006), 0.8, 2.3)
        ring(x, t - 0.02, ((2900, 0.03, 120), (4300, 0.02, 160))) # the comb and its wheel
        if k % 3 == 0:
            for g in ((220, 261.6, 329.6), (207.7, 246.9, 329.6), (174.6, 220, 261.6), (155.6, 220, 233.1))[k // 3]:
                bells(x, t, g, 0.26, 1.6)
        t += beat
        beat *= 1.02 if k < 5 else 1.14
    end = t - beat / 1.14
    ring(x, end, ((41.2, 1.2, 0.9), (58.3, 0.8, 1.1), (87.3, 0.4, 1.6)), 0.7, 0.05)
    moan(x, end + 0.3, 2.8, 92, 119, 0.3)
    whisper(x, end + 0.9, 1.3, 0.5)
    x = tape(x, 0.006, 0.7)
    write("victory", [hall(x, 0.8, 3, 3 * ear) for ear in (0, 1)], -15)


def writing():
    """The logo of YF Apps is written with a felt pen, and the strokes play its little tune. The times are those of Intro.cs:
    every stroke (from, to), then the dot. It is the only friendly sound here: the labyrinth has not begun yet."""
    random.seed(12)
    pace, sides = 1.4, (silence(4.6), silence(4.6))
    end = 1.6 * pace

    def both(make, side):
        """make: puts a sound into a channel. side: -1 left to 1 right."""
        x = silence(4.6)
        make(x)
        for channel, share in zip(sides, (1 - side, 1 + side)):
            gain = math.sqrt(share / 2)
            for i, s in enumerate(x):
                channel[i] += gain * s

    def pluck(x, start, f, gain, long=5):
        """A soft wooden key, like that of a kalimba."""
        ring(x, start, ((f, 1, long), (2 * f, 0.22, 2 * long), (3 * f, 0.1, 3 * long), (5.4 * f, 0.09, 26), (1.003 * f, 0.4, long)), gain, 0.003)

    def pen(x, start, long, size):
        """Felt on paper: the faster it goes, the louder and brighter."""
        low = band = grain = 0.0
        for i in range(int(long * RATE)):
            t = i / (long * RATE)
            speed = 4 * t * (1 - t) # the drawing goes by a smooth step, this is how fast
            grain += 0.02 * (random.uniform(-1, 1) - grain) # the paper is never even
            f = 2 * math.sin(math.pi * (700 + 2300 * speed) * size / RATE)
            low += f * band
            band += f * (random.uniform(-1, 1) - low - 0.75 * band)
            x[int(start * RATE) + i] += 0.34 * band * speed ** 1.3 * max(0.2, 1 + 7 * grain)
        ring(x, start, ((170, 0.6, 55), (390, 0.35, 80), (1250, 0.12, 150)), 0.3) # the tip meets the paper

    # from, to, where on the way from left to right, the tone: D major, upwards; it comes to rest with the dot
    for k, (start, stop, place, note) in enumerate(((0.1, 0.25, 22, 293.7), (0.2, 0.4, 28, 440), (0.4, 0.65, 43, 587.3), (0.6, 0.75, 39, 659.3),
                                                   (0.7, 1, 72, 740), (0.9, 1.2, 101, 880), (1.1, 1.4, 132, 987.8), (1.3, 1.6, 162, 1108.7))):
        side, start, stop = (place - 97) / 110, start * pace, stop * pace
        both(lambda x: pen(x, start, stop - start, 1 + 0.04 * k), side)
        both(lambda x: pluck(x, start + 0.015, note, 0.16 + 0.008 * k), 0.7 * side)

    def swell(x):
        """Warm air that rises until the dot is set."""
        for f, g in ((73.4, 0.1), (146.8, 0.09), (220, 0.05), (293.7, 0.03)):
            for i in range(int((end + 0.25) * RATE)):
                t = i / RATE
                x[i] += g * min(1, t / end) ** 2 * min(1, (end + 0.25 - t) / 0.25) * math.sin(TAU * f * t + 0.8 * math.sin(TAU * 0.7 * t))
    both(swell, 0)

    def dot(x):
        phase = 0
        for i in range(int(0.14 * RATE)): # a drop falls into the picture
            t = i / RATE
            phase += TAU * (420 + 5600 * t) / RATE
            x[int(end * RATE) + i] += 0.3 * math.sin(phase) * min(1, t / 0.002) * math.exp(-24 * t)
        ring(x, end, ((73.4, 0.34, 3.2), (146.8, 0.2, 2.6)), 1, 0.006)
    both(dot, 0.6)
    for k, (f, g) in enumerate(((293.7, 0.13), (440, 0.11), (587.3, 0.13), (740, 0.1), (1174.7, 0.15))): # the chord, as if stroked over
        both(lambda x: pluck(x, end + 0.012 * k, f, g, 1.7), (k - 2) * 0.25)
    for k, f in enumerate((2349.3, 2960, 3520, 4698.6)): # and it glitters
        both(lambda x: ring(x, end + 0.12 + 0.07 * k, ((f, 0.022, 5),), 1, 0.004), (-0.6, 0.6, -0.3, 0.8)[k])
    write("logo_writing", [hall(x, 0.2, 1.4, 3 * ear) for ear, x in enumerate(sides)], -18)


def thread():
    """The logo of the game: walls push up out of the ground (0.1 to 1.4), a burning thread runs through them (1.3 to 2.6) and lights the goal.
    The times are those of Intro.cs. The music begins at the same moment, in D minor like this."""
    random.seed(31)
    left, right = silence(5), silence(5)
    ground = silence(5)
    for k in range(10): # one letter after the other, stone on stone
        rustle(ground, 0.1 + 0.08 * k, 0.5, 150 + 12 * k, 1.2, 0.5, 1.4)
        ring(ground, 0.62 + 0.08 * k, ((62 + 3 * k, 0.16, 16), (143 + 5 * k, 0.07, 26)), 1, 0.004)
    low = band = 0.0
    start, long = 1.3, 1.3
    for i in range(int(long * RATE)):
        t = i / (long * RATE)
        way, speed = t * t * (3 - 2 * t), 4 * t * (1 - t)
        f = 2 * math.sin(math.pi * (1500 + 2600 * speed) / RATE)
        low += f * band
        band += f * (random.uniform(-1, 1) - low - 0.8 * band)
        s = 0.34 * band * (0.15 + speed) * min(1, t * 20) * (0.75 + 0.25 * math.sin(TAU * 31 * t * long)) # like a fuse
        s += 0.09 * speed * math.sin(TAU * (220 * t * long + 170 * way * t * long)) # and a tone that climbs with it
        j = int(start * RATE) + i
        left[j] += s * math.sqrt(1 - way * 0.85)
        right[j] += s * math.sqrt(0.15 + way * 0.85)
    for _ in range(26): # crackling, most of it where it is fastest
        t = random.triangular(0, 1)
        rustle(left if random.random() > t else right, start + t * long, 0.012, random.uniform(2200, 5200), 1.6, random.uniform(0.3, 0.8))
    # The goal: a flame takes hold, a deep blow, and bells
    rustle(ground, 2.58, 0.8, 300, 0.6, 0.45, 2.6)
    rustle(ground, 2.58, 0.5, 1300, 0.7, 0.3, 2.4)
    ring(ground, 2.6, ((36.7, 0.28, 2), (73.4, 0.24, 2.2), (110, 0.12, 2.6)), 1, 0.008)
    for k, f in enumerate((587.3, 880, 1174.7, 1396.9)):
        bells(left if k % 2 else right, 2.6 + 0.035 * k, f, 0.13, 2.2)
    write("logo_thread", [hall([a + 0.7 * b for a, b in zip(x, ground)], 0.4, 2, 3 * ear) for ear, x in enumerate((left, right))], -18)


def run(make):
    make()


if __name__ == "__main__":
    with Pool(6) as pool:
        pool.map(run, (menu, steps, doors, books, torch, room, book, shelf, realms, writing, thread), 1)
