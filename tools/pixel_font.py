"""A font of pixels, drawn here letter by letter: Latin with its accents and Cyrillic. Writes a TrueType file without any library.
Usage: python tools/pixel_font.py <file.ttf>"""
import struct, sys

DOT, EM, ASCENT, DESCENT = 100, 1100, 950, 250  # a capital is 7 dots high

# The rows from above; the last one stands on the line, or as many below it as is said here
BELOW = {**dict.fromkeys("gjpqy" "рф", 2), **dict.fromkeys(",;_„" "ЦЩдцщ", 1)}
LETTERS = """
A .###./#...#/#...#/#####/#...#/#...#/#...#
B ####./#...#/#...#/####./#...#/#...#/####.
C .###./#...#/#..../#..../#..../#...#/.###.
D ####./#...#/#...#/#...#/#...#/#...#/####.
E #####/#..../#..../####./#..../#..../#####
F #####/#..../#..../####./#..../#..../#....
G .###./#...#/#..../#.###/#...#/#...#/.###.
H #...#/#...#/#...#/#####/#...#/#...#/#...#
I ###/.#./.#./.#./.#./.#./###
J ..###/...#./...#./...#./...#./#..#./.##..
K #...#/#..#./#.#../##.../#.#../#..#./#...#
L #.../#.../#.../#.../#.../#.../####
M #...#/##.##/#.#.#/#.#.#/#...#/#...#/#...#
N #...#/##..#/#.#.#/#..##/#...#/#...#/#...#
O .###./#...#/#...#/#...#/#...#/#...#/.###.
P ####./#...#/#...#/####./#..../#..../#....
Q .###./#...#/#...#/#...#/#.#.#/#..#./.##.#
R ####./#...#/#...#/####./#.#../#..#./#...#
S .####/#..../#..../.###./....#/....#/####.
T #####/..#../..#../..#../..#../..#../..#..
U #...#/#...#/#...#/#...#/#...#/#...#/.###.
V #...#/#...#/#...#/#...#/#...#/.#.#./..#..
W #...#/#...#/#...#/#.#.#/#.#.#/##.##/#...#
X #...#/#...#/.#.#./..#../.#.#./#...#/#...#
Y #...#/#...#/.#.#./..#../..#../..#../..#..
Z #####/....#/...#./..#../.#.../#..../#####
a .###./....#/.####/#...#/.####
b #..../#..../#.##./##..#/#...#/#...#/####.
c .###/#.../#.../#.../.###
d ....#/....#/.##.#/#..##/#...#/#...#/.####
e .###./#...#/#####/#..../.###.
f ..##/.#../.#../###./.#../.#../.#..
g .####/#...#/#...#/#...#/.####/....#/.###.
h #..../#..../#.##./##..#/#...#/#...#/#...#
i #/./#/#/#/#/#
j ..#/.../..#/..#/..#/..#/..#/#.#/.#.
k #.../#.../#..#/#.#./##../#.#./#..#
l #./#./#./#./#./#./.#
m ##.#./#.#.#/#.#.#/#.#.#/#.#.#
n #.##./##..#/#...#/#...#/#...#
o .###./#...#/#...#/#...#/.###.
p ####./#...#/#...#/#...#/####./#..../#....
q .####/#...#/#...#/#...#/.####/....#/....#
r #.##/##../#.../#.../#...
s .####/#..../.###./....#/####.
t .#../.#../###./.#../.#../.#../..##
u #...#/#...#/#...#/#..##/.##.#
v #...#/#...#/#...#/.#.#./..#..
w #...#/#...#/#.#.#/#.#.#/.#.#.
x #...#/.#.#./..#../.#.#./#...#
y #...#/#...#/#...#/#..##/.##.#/....#/.###.
z #####/...#./..#../.#.../#####
0 .###./#...#/#..##/#.#.#/##..#/#...#/.###.
1 ..#../.##../..#../..#../..#../..#../.###.
2 .###./#...#/....#/...#./..#../.#.../#####
3 #####/...#./..#../...#./....#/#...#/.###.
4 ...#./..##./.#.#./#..#./#####/...#./...#.
5 #####/#..../####./....#/....#/#...#/.###.
6 ..##./.#.../#..../####./#...#/#...#/.###.
7 #####/....#/...#./..#../.#.../.#.../.#...
8 .###./#...#/#...#/.###./#...#/#...#/.###.
9 .###./#...#/#...#/.####/....#/...#./.##..
! #/#/#/#/#/./#
" #.#/#.#/.../.../.../.../...
# .#.#./.#.#./#####/.#.#./#####/.#.#./.#.#.
$ ..#../.####/#.#../.###./..#.#/####./..#..
% ##..#/##..#/...#./..#../.#.../#..##/#..##
& .##../#..#./#.#../.#.../#.#.#/#..#./.##.#
' #/#/./././././.
( .#/#./#./#./#./#./.#
) #./.#/.#/.#/.#/.#/#.
* ..#../#.#.#/.###./#.#.#/..#../.....
+ ..#../..#../#####/..#../..#../.....
, .#/.#/#.
- ###/.../.../...
. #
/ ....#/....#/...#./..#../.#.../#..../#....
: #/././#/.
; .#/../../.#/.#/#.
< ...#/..#./.#../#.../.#../..#./...#
= ####/..../####/..../....
> #.../.#../..#./...#/..#./.#../#...
? .###./#...#/....#/...#./..#../...../..#..
@ .###./#...#/#.###/#.#.#/#.###/#..../.###.
[ ##/#./#./#./#./#./##
\\ #..../#..../.#.../..#../...#./....#/....#
] ##/.#/.#/.#/.#/.#/##
^ ..#../.#.#./#...#/...../...../...../.....
_ #####
` #./.#/../../../../..
{ ..#/.#./.#./#../.#./.#./..#
| #/#/#/#/#/#/#
} #../.#./.#./..#/.#./.#./#..
~ .##.#/#.##./...../.....
ß .##./#..#/#..#/#.#./#..#/#..#/#.#.
¡ #/./#/#/#/#/#
¿ ..#../...../..#../.#.../#..../#...#/.###.
« ..#..#/.#..#./#..#../.#..#./..#..#
» #..#../.#..#./..#..#/.#..#./#..#..
° .#./#.#/.#./.../.../.../...
· #/././.
× #.#/.#./#.#/...
– ####/..../..../....
— ######/....../....../......
… #.#.#
„ .#.#/.#.#/#.#.
ı .#./.#./.#./.#./.#.
Б #####/#..../#..../####./#...#/#...#/####.
Г #####/#..../#..../#..../#..../#..../#....
Д ..##./.#.#./.#.#./.#.#./.#.#./#####/#...#
Ж #.#.#/#.#.#/.###./..#../.###./#.#.#/#.#.#
З .###./#...#/....#/..##./....#/#...#/.###.
И #...#/#...#/#..##/#.#.#/##..#/#...#/#...#
Л ..###/.#..#/.#..#/.#..#/.#..#/.#..#/#...#
П #####/#...#/#...#/#...#/#...#/#...#/#...#
У #...#/#...#/#...#/.####/....#/#...#/.###.
Ф ..#../.###./#.#.#/#.#.#/#.#.#/.###./..#..
Ц #..#./#..#./#..#./#..#./#..#./#..#./#####/....#
Ч #...#/#...#/#...#/.####/....#/....#/....#
Ш #.#.#/#.#.#/#.#.#/#.#.#/#.#.#/#.#.#/#####
Щ #.#.#./#.#.#./#.#.#./#.#.#./#.#.#./#.#.#./######/.....#
Ъ ##.../.#.../.#.../.###./.#..#/.#..#/.###.
Ы #...#/#...#/#...#/##..#/#.#.#/#.#.#/##..#
Ь #..../#..../#..../####./#...#/#...#/####.
Э .###./#...#/....#/..###/....#/#...#/.###.
Ю #..#./#.#.#/#.#.#/###.#/#.#.#/#.#.#/#..#.
Я .####/#...#/#...#/.####/..#.#/.#..#/#...#
б ...##/.##../#..../####./#...#/#...#/.###.
в ####./#...#/####./#...#/####.
г ####/#.../#.../#.../#...
д ..##./.#.#./.#.#./.#.#./#####/#...#
ж #.#.#/.###./..#../.###./#.#.#
з ####./....#/.###./....#/####.
и #...#/#..##/#.#.#/##..#/#...#
к #..#/#.#./##../#.#./#..#
л ..###/.#..#/.#..#/.#..#/#...#
м #...#/##.##/#.#.#/#...#/#...#
н #...#/#...#/#####/#...#/#...#
п #####/#...#/#...#/#...#/#...#
т #####/..#../..#../..#../..#..
ф ..#../..#../.###./#.#.#/#.#.#/#.#.#/.###./..#../..#..
ц #..#./#..#./#..#./#..#./#####/....#
ч #...#/#...#/.####/....#/....#
ш #.#.#/#.#.#/#.#.#/#.#.#/#####
щ #.#.#./#.#.#./#.#.#./#.#.#./######/.....#
ъ ##.../.#.../.###./.#..#/.###.
ы #...#/#...#/##..#/#.#.#/##..#
ь #.../#.../###./#..#/###.
э ####./....#/.####/....#/####.
ю #..#./#.#.#/###.#/#.#.#/#..#.
я .####/#...#/.####/.#..#/#...#
"""
SAME = dict(zip("АВЕКМНОРСТХаеорсух“”’‘", "ABEKMHOPCTXaeopcyx\"\"''"))
MARKS = {"¨": ("#.#", "ÄÖÜËÏäöüëïЁё", "AOUEIaoueıEe"), "´": ("..#/.#.", "ÁÉÍÓÚáéíóú", "AEIOUaeıou"), "`": ("#../.#.", "ÀÈÌÒÙàèìòù", "AEIOUaeıou"),
         "^": (".#./#.#", "ÂÊÎÔÛâêîôû", "AEIOUaeıou"), "~": (".#.#/#.#.", "ÃÕÑãõñ", "AONaon"), "˘": ("#.#/.#.", "Йй", "Ии")}


def dots():
    """Which dots each letter has, as (from the left, above the line), and how wide it is."""
    drawn = {}
    for line in LETTERS.strip().split("\n"):
        letter, rows = line[0], line.split(" ", 1)[1].split("/")
        low = -BELOW.get(letter, 0)
        assert len({len(row) for row in rows}) == 1, line
        drawn[letter] = {(x, len(rows) - 1 - y + low) for y, row in enumerate(rows) for x, dot in enumerate(row) if dot == "#"}, len(rows[0])
    for letter, other in SAME.items():
        drawn[letter] = drawn[other]
    for mark, letters, bases in MARKS.values():
        rows = mark.split("/")
        for letter, base in zip(letters, bases):
            on, wide = drawn[base]
            left, up = (wide - len(rows[0])) // 2, max(y for _, y in on) + 2
            drawn[letter] = on | {(left + x, up + len(rows) - 1 - y) for y, row in enumerate(rows) for x, dot in enumerate(row) if dot == "#"}, wide
    for letter, base in (("Ç", "C"), ("ç", "c")):
        on, wide = drawn[base]
        drawn[letter] = on | {(2, -1), (1, -2), (2, -2)}, wide
    return drawn


def outlines(on):
    """Goes round all dots that touch, clockwise, and round their holes the other way."""
    ways = {}
    for x, y in on:
        for a, b, beside in (((x, y), (x, y + 1), (x - 1, y)), ((x, y + 1), (x + 1, y + 1), (x, y + 1)), ((x + 1, y + 1), (x + 1, y), (x + 1, y)), ((x + 1, y), (x, y), (x, y - 1))):
            if beside not in on:
                ways.setdefault(a, []).append(b)
    while ways:
        start = at = next(iter(ways))
        line, going = [], None
        while True:
            turns = ways[at]
            # Where two dots touch only at a corner it turns right: they stay apart
            to = turns[0] if len(turns) == 1 else min(turns, key=lambda b: (going[0] * (b[1] - at[1]) - going[1] * (b[0] - at[0])) if going else 0)
            turns.remove(to)
            if not turns:
                del ways[at]
            way = (to[0] - at[0], to[1] - at[1])
            if way != going:
                line.append(at)
            at, going = to, way
            if at == start:
                break
        if (line[1][0] - line[0][0], line[1][1] - line[0][1]) != (0, 0) and going == (max(-1, min(1, line[1][0] - line[0][0])), max(-1, min(1, line[1][1] - line[0][1]))):
            line = line[1:]  # it began in the middle of a side
        yield line


def write(path, name="Labryothek Pixel"):
    drawn = {" ": (set(), 2), **dots()}
    drawn["\u00a0"] = drawn[" "]
    order = sorted(drawn, key=ord)
    box = {(x, y) for x in (0, 4) for y in range(7)} | {(x, y) for x in range(5) for y in (0, 6)}  # what no letter was drawn for
    glyphs, sizes, most = [], [], (0, 0)
    for on, wide in [(box, 5)] + [drawn[c] for c in order]:
        lines = list(outlines(on))
        points = [(x * DOT, y * DOT) for line in lines for x, y in line]
        most = max(most[0], len(points)), max(most[1], len(lines))
        data = b""
        if points:
            xs, ys = zip(*points)
            data = struct.pack(">5h", len(lines), min(xs), min(ys), max(xs), max(ys))
            ends, count = [], -1
            for line in lines:
                count += len(line)
                ends.append(count)
            data += struct.pack(f">{len(ends)}HH", *ends, 0) + b"\1" * len(points)
            for all_ in (xs, ys):
                data += struct.pack(f">{len(all_)}h", *(b - a for a, b in zip((0,) + all_, all_)))
            data += b"\0" * (-len(data) % 4)
        glyphs.append(data)
        sizes.append(((wide + 1) * DOT, min((x for x, _ in points), default=0)))

    runs = []  # letters that follow each other: (first, last, glyph of the first)
    for i, c in enumerate(order, 1):
        if runs and ord(c) == runs[-1][1] + 1:
            runs[-1][1] += 1
        else:
            runs.append([ord(c), ord(c), i])
    runs.append([0xffff, 0xffff, 0])
    n = len(runs)
    power = 1 << n.bit_length() - 1
    cmap = struct.pack(">4H", 2 * n, 2 * power, n.bit_length() - 1, 2 * (n - power)) + struct.pack(f">{n}HH", *(r[1] for r in runs), 0) + struct.pack(f">{n}H", *(r[0] for r in runs)) \
        + struct.pack(f">{n}H", *((r[2] - r[0]) % 65536 for r in runs)) + b"\0\0" * n
    cmap = struct.pack(">4HI", 0, 1, 3, 1, 12) + struct.pack(">3H", 4, len(cmap) + 6, 0) + cmap
    places = [0]
    for data in glyphs:
        places.append(places[-1] + len(data))
    words = {1: name, 2: "Regular", 4: name, 6: name.replace(" ", "")}
    text = b"".join(w.encode("utf-16-be") for w in words.values())
    at, records = 0, b""
    for number, word in words.items():
        records += struct.pack(">6H", 3, 1, 0x409, number, 2 * len(word), at)
        at += 2 * len(word)
    widest = max(w for w, _ in sizes)
    tables = {
        "OS/2": struct.pack(">H h H H H 11h 10s 4I 4s H H H 3h 2H 2I 2h 3H", 4, 600, 400, 5, 0, *[300] * 4, *[300] * 4, 100, 300, 0, bytes(10), 0x207, 0, 0, 0, b"YFRO", 0x40, 32, 0x451, ASCENT, -DESCENT, 0, ASCENT, DESCENT, 5, 0, 500, 700, 0, 32, 1),
        "cmap": cmap, "glyf": b"".join(glyphs),
        "head": struct.pack(">4I 2H 2Q 4h 2H 3h", 0x10000, 0x10000, 0, 0x5f0f3cf5, 3, EM, 0, 0, 0, -DESCENT, widest, 1000, 0, 8, 2, 1, 0),
        "hhea": struct.pack(">I 3h H 11h H", 0x10000, ASCENT, -DESCENT, 0, widest, 0, 0, widest, 1, 0, 0, *[0] * 5, len(sizes)),
        "hmtx": b"".join(struct.pack(">Hh", *s) for s in sizes), "loca": struct.pack(f">{len(places)}I", *places),
        "maxp": struct.pack(">I 14H", 0x10000, len(glyphs), *most, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0),
        "name": struct.pack(">3H", 0, len(words), 6 + len(records)) + records + text, "post": struct.pack(">2I 2h 5I", 0x30000, 0, -100, 100, 0, 0, 0, 0, 0)
    }
    total = lambda data: sum(struct.unpack(f">{(len(data) + 3) // 4}I", data + b"\0" * (-len(data) % 4))) & 0xffffffff
    n, body = len(tables), b""
    power = 1 << n.bit_length() - 1
    top = struct.pack(">I4H", 0x10000, n, 16 * power, n.bit_length() - 1, 16 * (n - power))
    for tag, data in sorted(tables.items()):
        top += struct.pack(">4s3I", tag.encode(), total(data), 12 + 16 * n + len(body), len(data))
        body += data + b"\0" * (-len(data) % 4)
    file = bytearray(top + body)
    head = struct.unpack(">I", top[top.index(b"head") + 8:][:4])[0]
    file[head + 8:head + 12] = struct.pack(">I", (0xb1b0afba - total(bytes(file))) & 0xffffffff)
    with open(path, "wb") as out:
        out.write(file)


if __name__ == "__main__":
    write(sys.argv[1])
