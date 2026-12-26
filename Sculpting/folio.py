"""Writes the open book on the lectern: two old pages in a quill hand, with a labyrinth drawn on the left one.

  python Sculpting/folio.py        (needs Pillow)

The result is Labryothek/Pictures/folio.png; Sculpting/furniture.py lays it over the pages.
"""
import math
import os
import random

from PIL import Image, ImageChops, ImageDraw, ImageFilter

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Labryothek", "Pictures", "folio.png")
WIDE, HIGH, FINE = 1024, 704, 3  # drawn larger, then shrunk
rng = random.Random(12)
INK, RED = (52, 30, 16), (122, 26, 16)


def paper():
    """Yellowed, browner towards the edges and the fold, with stains."""
    clouds = Image.new("L", (WIDE, HIGH), 128)
    for cells, much in ((6, 0.5), (24, 0.3), (110, 0.2)):
        small = Image.new("L", (cells, cells * HIGH // WIDE + 1))
        small.putdata([rng.randint(0, 255) for _ in range(small.width * small.height)])
        clouds = Image.blend(clouds, small.resize((WIDE, HIGH), Image.BICUBIC), much)
    age = Image.new("L", (WIDE, HIGH), 0)
    d = ImageDraw.Draw(age)
    for x0 in (0, WIDE // 2):
        d.rectangle((x0 + 20, 16, x0 + WIDE // 2 - 20, HIGH - 16), fill=255)
    age = age.filter(ImageFilter.GaussianBlur(26))
    age = ImageChops.multiply(age, clouds.point(lambda v: min(255, 150 + v)))
    page = Image.composite(Image.new("RGB", (WIDE, HIGH), (226, 205, 160)), Image.new("RGB", (WIDE, HIGH), (150, 112, 66)), age)
    stains = Image.new("L", (WIDE, HIGH), 0)
    d = ImageDraw.Draw(stains)
    for _ in range(5):
        x, y, r = rng.randint(0, WIDE), rng.randint(0, HIGH), rng.randint(14, 52)
        d.ellipse((x - r, y - r, x + r, y + r), fill=26, outline=60, width=3)
    return Image.composite(Image.new("RGB", (WIDE, HIGH), (120, 80, 40)), page, stains.filter(ImageFilter.GaussianBlur(3)))


def quill(d, line, wide, ink):
    """Broad where it goes down, thin where it goes up."""
    for (ax, ay), (bx, by) in zip(line, line[1:]):
        r = wide * (0.32 + 0.68 * max(0, min(1, (by - ay) / (math.hypot(bx - ax, by - ay) + 1e-6) * 0.6 + 0.4)))
        d.line((ax, ay, bx, by), fill=ink, width=max(1, round(2 * r)))
        d.ellipse((bx - r, by - r, bx + r, by + r), fill=ink)


def word(d, x, y, size, letters, ink):
    """Letters that are none, but have the rhythm of a hand. Returns where it ends."""
    line = [(x, y)]
    for _ in range(letters):
        kind, w = rng.choice("nnnuueeoolldgi"), size * rng.uniform(0.42, 0.6)
        up = {"l": 2.1, "d": 2.0}.get(kind, 1) * size
        for k in range(1, 13):
            t = k / 12
            if kind in "ld":   # a loop upwards
                px, py = w * (t + 0.35 * math.sin(math.tau * t)), up * math.sin(math.pi * t)
            elif kind == "g":  # and one downwards
                px, py = w * (t - 0.3 * math.sin(math.tau * t)), size * (0.9 * math.sin(math.pi * min(1, t * 2)) if t < 0.5 else -1.15 * math.sin(math.pi * (t - 0.5) * 2))
            elif kind in "eo":
                px, py = w * (t + 0.28 * math.sin(math.tau * t)), size * math.sin(math.pi * t) ** 0.8
            elif kind == "i":
                px, py = w * 0.6 * t, size * math.sin(math.pi * t)
            else:
                px, py = w * 1.3 * t, size * abs(math.sin(math.tau * t)) ** 0.7
            line.append((x + px + 0.3 * py, y - py))
        x += w * {"i": 0.6, "n": 1.3, "u": 1.3}.get(kind, 1)
    quill(d, line, size * 0.13, ink)
    return x


def text(d, left, right, top, bottom, first=None):
    size, step = 7.2 * FINE, 24 * FINE
    y, row = top, 0
    while y < bottom:
        x = left + (74 * FINE if first and row < 3 else 0)
        end = right if rng.random() > 0.13 else left + (right - left) * rng.uniform(0.4, 0.8)
        while x < end - 24 * FINE:
            x = word(d, x, y + rng.uniform(-1, 1) * FINE, size * rng.uniform(0.94, 1.05), rng.randint(2, max(2, min(8, int((end - x) / size / 0.62)))), INK) + size * 0.95
        y, row = y + step, row + 1
    if first:  # a large red letter in a frame of tendrils
        x, y, s = left, top - 17 * FINE, 62 * FINE
        d.rectangle((x, y, x + s, y + s), outline=RED, width=2 * FINE)
        d.arc((x + s * 0.2, y + s * 0.16, x + s * 0.86, y + s * 0.84), 40, 320, fill=RED, width=7 * FINE)
        d.line((x + s * 0.5, y + s * 0.14, x + s * 0.5, y + s * 0.86), fill=RED, width=4 * FINE)
        for k in range(26):
            a, r = k * 2.4, s * (0.36 + 0.09 * (k % 3))
            cx, cy = x + s / 2 + r * math.cos(a), y + s / 2 + r * math.sin(a)
            d.ellipse((cx - 2.5 * FINE, cy - 2.5 * FINE, cx + 2.5 * FINE, cy + 2.5 * FINE), outline=INK, width=FINE)


def labyrinth(d, x, y, r):
    rings = 9
    for i in range(1, rings + 1):
        q, gaps = r * i / rings, sorted(rng.uniform(0, 360) for _ in range(2 if i > 2 else 1))
        gap = 17 * rings / i / 2.4
        starts = [g + gap / 2 for g in gaps]
        ends = [g - gap / 2 for g in gaps[1:]] + [gaps[0] + 360 - gap / 2]
        for a, b in zip(starts, ends):
            if b > a:
                d.arc((x - q, y - q, x + q, y + q), a, b, fill=INK, width=int((2.6 if i == rings else 1.8) * FINE))
        if i < rings:
            for _ in range(2 + i // 2):
                a, out = rng.uniform(0, math.tau), r * (i + 1) / rings
                d.line((x + q * math.cos(a), y + q * math.sin(a), x + out * math.cos(a), y + out * math.sin(a)), fill=INK, width=int(1.8 * FINE))
    d.ellipse((x - r * 0.05, y - r * 0.05, x + r * 0.05, y + r * 0.05), fill=RED)


ink = Image.new("RGB", (WIDE * FINE, HIGH * FINE), (255, 255, 255))
draw = ImageDraw.Draw(ink)
at = lambda *v: [q * FINE for q in v]
labyrinth(draw, *at(262, 262, 168))
text(draw, *at(84, 440, 486, 630))
text(draw, *at(584, 940, 104, 630), first=True)
ink = ink.resize((WIDE, HIGH), Image.LANCZOS).filter(ImageFilter.GaussianBlur(0.35))
ImageChops.multiply(paper(), ink).quantize(256, method=Image.Quantize.MAXCOVERAGE).save(OUT, optimize=True)
print("written", os.path.getsize(OUT) // 1024, "KB")
