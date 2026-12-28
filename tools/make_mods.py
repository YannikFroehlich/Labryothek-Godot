"""Makes the three example mods in Mods/: mazes, sounds, surfaces, and what they look like in the list (but for moonlit-library/preview.jpg: that is a picture of the game).
Python with Pillow, run from the root of the repository: python tools/make_mods.py [mazes] [sounds] [looks] [previews]"""
import json, math, os, random, sys
from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageOps
import make_room_sounds as sounds
from make_room_sounds import RATE, hall, resonate, ring, rustle, silence

MODS = "Mods/"


class Maze:
    """A plan as the Level Builder saves it."""

    def __init__(self, size, realm="Library"):
        self.size, self.realm, self.nodes, self.ways, self.start, self.goal = size, realm, [], [], 0, 0

    def node(self, x, z, shape=None, wide=0, deep=0, turn=0, tall=False, key=None):
        self.nodes.append(dict(X=round(x, 3), Z=round(z, 3), Shape=shape, Wide=wide, Deep=deep or wide, Turn=round(turn, 4), Tall=tall, Key=key))
        return len(self.nodes) - 1

    def way(self, a, b, door=None, half=0.75):
        self.ways.append(dict(From=a, To=b, Half=half, Door=door))

    def path(self, *nodes):
        for a, b in zip(nodes, nodes[1:]):
            self.way(a, b)

    def save(self, name):
        with open(f"{MODS}three-old-plans/Mazes/{name}.json", "w", encoding="utf-8", newline="\n") as file:
            json.dump(dict(Size=self.size, Realm=self.realm, Nodes=self.nodes, Ways=self.ways, Start=self.start, Goal=self.goal), file, indent=1)


def rota():
    """A wheel: the golden book is in the hub, the start on the rim. Three keys open the way."""
    m, c = Maze(44), 22
    at = lambda k, r: (c + r * math.sin(k * math.pi / 4), c + r * math.cos(k * math.pi / 4))
    hub = m.node(c, c, "Round", 4.6, tall=True)
    inner = [m.node(*at(k, 9.6)) for k in range(8)]
    keys = {2: "Gold", 5: "Blue", 7: "Purple"}
    rim = [m.node(*at(k, 17.4), "Round" if k % 2 == 0 else "Square", 2.1, turn=k * math.pi / 4, key=keys.get(k)) if k in (0, 2, 4, 5, 7) else m.node(*at(k, 17.4)) for k in range(8)]
    m.way(hub, inner[4], "Purple", 1)
    for k in (0, 1, 3, 4, 6):
        m.way(inner[k], inner[(k + 1) % 8])
    for k in (0, 1, 3, 4, 6):
        m.way(inner[k], rim[k])
    m.way(inner[2], rim[2])
    m.way(inner[5], rim[5], "Gold")
    m.way(inner[7], rim[7], "Blue")
    for k in (0, 2, 3, 6):
        if k != 6:
            m.way(rim[k], rim[k + 1])
    m.way(rim[5], rim[6])
    m.start, m.goal = rim[0], hub
    m.save("Rota")


def cochlea():
    """A spiral: a long way round, with short cuts for those who have the keys."""
    m = Maze(44, "Cellar")
    corners = [(5, 5), (39, 5), (39, 39), (5, 39), (5, 11), (33, 11), (33, 33), (11, 33), (11, 17), (27, 17), (27, 27)]
    line = [m.node(5, 5, "Round", 2)] + [m.node(x, z) for x, z in corners[1:]]
    middle = m.node(18.5, 25, "Oval", 4.2, 3.2, tall=True)
    # Where the short cuts begin and end
    cut = {name: m.node(x, z) for name, (x, z) in dict(a=(22, 5), b=(22, 11), c=(39, 22), d=(33, 22), e=(22, 39), f=(22, 33), g=(5, 25), h=(11, 25), i=(33, 27)).items()}
    m.path(line[0], cut["a"], line[1], cut["c"], line[2], cut["e"], line[3], cut["g"], line[4], cut["b"], line[5], cut["d"], cut["i"], line[6], cut["f"], line[7], cut["h"], line[8], line[9], line[10])
    m.way(line[10], middle, "Purple", 1)
    m.way(cut["a"], cut["b"])
    m.way(cut["c"], cut["d"], "Blue")
    m.way(cut["e"], cut["f"], "Gold")
    m.way(cut["g"], cut["h"], "Blue")
    m.way(cut["i"], line[10], "Gold")
    for x, z, near, key in ((39, 39, 2, "Gold"), (33, 11, 5, "Blue"), (11, 17, 8, "Purple")):
        m.nodes[line[near]].update(Shape="Square", Wide=1.9, Deep=1.9, Key=key)
    m.start, m.goal = line[0], middle
    m.save("Cochlea")


def claustrum():
    """A cloister: a walk round a high court, with twelve cells behind it."""
    m = Maze(46, "Attic")
    court = m.node(23, 23, "Cut", 5.6, tall=True)
    turn = lambda x, z, k: ((x, z), (46 - z, x), (46 - x, 46 - z), (z, 46 - x))[k]  # the four sides are the same, but for what is in the cells
    keys = {1: "Gold", 6: "Blue", 11: "Purple"}
    doors = {4: "Gold", 6: "Gold", 9: "Blue", 11: "Blue", 8: "Purple"}
    corner = [m.node(*turn(11, 11, k)) for k in range(4)]
    for k in range(4):
        walk = [m.node(*turn(x, 11, k)) for x in (16, 23, 30)]
        m.path(corner[k], *walk, corner[(k + 1) % 4])
        for i, x in enumerate((16, 23, 30)):
            cell = 3 * k + i
            room = m.node(*turn(x, 5.2, k), "Apse" if i == 1 else "Square", 2.1, turn=k * math.pi / 2, key=keys.get(cell))
            m.way(walk[i], room, doors.get(cell))
            if cell == 0:
                m.start = room
            if cell == 8:
                m.goal = room
        if k in (0, 2):
            m.way(walk[1], court, half=1)
        else:  # from here the court is only seen through a side door
            m.way(walk[0], court)
    m.save("Claustrum")


def night():
    """The room in the rain, loops: drops on the roof high above, gusts, two thunderstorms far away."""
    random.seed(5)
    rate, seconds, fade = 22050, 64, 4
    n = (seconds + fade) * rate
    far = [0.0] * n
    for t, g in ((13.0, 1.0), (15.4, 0.5), (44.5, 0.8), (47.6, 0.35)):
        rustle(far, t, 6.5, 62, 0.9, 3.2 * g, 3.2, rate)
        rustle(far, t + 0.4, 5, 120, 0.8, 1.3 * g, 2.6, rate)
        for _ in range(9):
            rustle(far, t + random.uniform(0, 3), random.uniform(0.3, 1.1), random.uniform(45, 95), 1, 1.6 * g * random.random(), 2, rate)
    ears = []
    for ear in (0, 1):
        air = [random.uniform(-1, 1) for _ in range(n)]
        roof, high, low = resonate(air, 620, 0.5, rate), resonate(air, 2600, 0.6, rate), resonate(air, 90, 0.8, rate)
        drops = [0.0] * n
        for _ in range(68 * 26):
            f = random.uniform(480, 2100)
            ring(drops, random.uniform(0, seconds + fade - 0.2), ((f, 1, random.uniform(50, 130)), (f * 1.9, 0.3, 160)), 0.05 * random.random() ** 2, 0.001, rate)
        drops, storm = hall(drops, 1.2, 2.2, 3 * ear, rate), hall(far, 2.4, 2.6, 3 * ear, rate)
        x = []
        for i in range(n):
            t = i / rate
            gust = 0.62 + 0.38 * math.sin(math.tau * t / 17 + ear * 0.6) * math.sin(math.tau * t / 7.3)
            drone = 0.03 * math.sin(math.tau * 41.2 * t) + 0.025 * math.sin(math.tau * 43.6 * t)
            x.append(0.30 * roof[i] * gust + 0.10 * high[i] * gust + 0.4 * low[i] + drops[i] + 0.4 * storm[i] + drone)
        size, over = seconds * rate, fade * rate
        ears.append([x[i] * math.sin(math.pi / 2 * i / over) + x[size + i] * math.cos(math.pi / 2 * i / over) if i < over else x[i] for i in range(size)])
    sounds.write("room", ears, -16, rate)


def leaks():
    """The roof leaks into tin buckets; and drops for the menu."""
    random.seed(9)
    for k, f in ((1, 930), (2, 1170), (3, 780)):
        x = silence(1.6)
        ring(x, 0.01, ((f, 1, 9), (f * 2.41, 0.4, 14), (f * 3.9, 0.2, 24), (f * 0.5, 0.3, 12)), 0.6)
        rustle(x, 0.012, 0.05, 3200, 0.9, 0.5, 2)
        ring(x, 0.13, ((f * 1.3, 0.3, 40),), 0.3)
        sounds.write(f"drip{k}", [hall(x, 1.0, 2.2)], -29)
    hover, click = silence(0.5), silence(1.6)
    ring(hover, 0.005, ((1480, 1, 42), (2210, 0.3, 60)), 0.5)
    ring(click, 0.005, ((640, 1, 16), (1545, 0.5, 26), (2490, 0.2, 40)), 0.6)
    rustle(click, 0.01, 0.12, 2600, 0.7, 0.8, 2.4)
    for t in (0.14, 0.2, 0.31):
        ring(click, t, ((random.uniform(1200, 2200), 1, 50),), 0.16)
    sounds.write("menu_hover", [hover], -27)
    sounds.write("menu_click", [hall(click, 0.7, 1.8)], -22)


def looks():
    """Cold stone, black wood and blue leather, from the photos of the game (all CC0, polyhaven.com)."""
    for name, tint in (("stone_tiles_02", (0.5, 0.85, 1.5)), ("dark_wood", (0.45, 0.85, 1.7)), ("calm_wood", (0.5, 0.95, 1.6)), ("leather_red_03", (0.3, 0.8, 2.4))):
        photo = Image.open(f"Labryothek/Looks/{name}_color.webp").convert("L").resize((1024, 1024), Image.LANCZOS)
        Image.merge("RGB", [photo.point(lambda light: min(255, round(light * part))) for part in tint]).save(f"{MODS}moonlit-library/Looks/{name}_color.webp", quality=86, method=6)


def plan(name, size):
    """A maze in ink, as an architect would draw it. The ways are cut out of what is black."""
    with open(f"{MODS}three-old-plans/Mazes/{name}.json", encoding="utf-8") as file:
        maze = json.load(file)
    scale, nodes = 4 * size / maze["Size"], maze["Nodes"]
    ink = Image.new("L", (4 * size, 4 * size))
    draw = ImageDraw.Draw(ink)
    for wall, light in ((0.45, 255), (0, 0)):
        for way in maze["Ways"]:
            a, b = nodes[way["From"]], nodes[way["To"]]
            r = way["Half"] + wall
            draw.line([(a["X"] * scale, a["Z"] * scale), (b["X"] * scale, b["Z"] * scale)], light, round(2 * r * scale))
            for n in (a, b):
                draw.ellipse([(n["X"] - r) * scale, (n["Z"] - r) * scale, (n["X"] + r) * scale, (n["Z"] + r) * scale], light)
        for n in nodes:
            if n["Shape"]:
                w, d = n["Wide"] + wall, n["Deep"] + wall
                corners = {"Square": 4, "Cut": 8}.get(n["Shape"], 48)
                out = 1 / math.cos(math.pi / corners) if corners < 48 else 1
                draw.polygon([((n["X"] + w * out * math.sin(n["Turn"] + math.tau * (k + 0.5) / corners)) * scale, (n["Z"] + d * out * math.cos(n["Turn"] + math.tau * (k + 0.5) / corners)) * scale) for k in range(corners)], light)
    marks = Image.new("RGB", ink.size, "#2a1a10")
    draw, pen = ImageDraw.Draw(marks), ImageDraw.Draw(ink)
    for n, color, r in [(n, {"Gold": "#c08a1e", "Blue": "#2f5fa8", "Purple": "#7d3f9c"}[n["Key"]], 0.9) for n in nodes if n["Key"]] + [(nodes[maze["Goal"]], "#a01c14", 1.5), (nodes[maze["Start"]], "#3f7a34", 0.9)]:
        box = [(n["X"] - r) * scale, (n["Z"] - r) * scale, (n["X"] + r) * scale, (n["Z"] + r) * scale]
        draw.rectangle([box[0] - 2, box[1] - 2, box[2] + 2, box[3] + 2], color), pen.ellipse(box, 255)
    return marks.resize((size, size), Image.LANCZOS), ink.resize((size, size), Image.LANCZOS)


def previews():
    """640 x 360. The plans on old paper, and the tower of the paintings in the rain."""
    random.seed(3)
    paper = Image.effect_noise((160, 90), 60).resize((640, 360), Image.BICUBIC).filter(ImageFilter.GaussianBlur(6))
    edge = ImageOps.invert(Image.radial_gradient("L").resize((900, 620))).crop((130, 130, 770, 490))
    sheet = Image.merge("RGB", [ImageChops.multiply(paper.point(lambda v, c=c: min(255, round(c * (0.8 + v / 640)))), edge.point(lambda v: min(255, 95 + round(1.1 * v)))) for c in (232, 210, 165)])
    for name, at in (("Rota", (14, 72)), ("Cochlea", (216, 58)), ("Claustrum", (420, 74))):
        marks, ink = plan(name, 206)
        sheet.paste(marks, at, ink)
    sheet.save(f"{MODS}three-old-plans/preview.jpg", quality=88)

    tower = Image.open("Labryothek/Pictures/gemaelde.png").convert("RGB").crop((1536 + 12, 40, 1536 + 500, 40 + 275)).resize((640, 360), Image.LANCZOS)
    night = Image.merge("RGB", [band.point(lambda v, k=k: round(v * k)) for band, k in zip(tower.split(), (0.75, 0.85, 1))])
    flash, rain = Image.new("L", (1280, 720)), Image.new("L", (1280, 720))
    draw, x, y = ImageDraw.Draw(flash), 330, 0
    while y < 420:
        to = (x + random.randint(-34, 40), y + random.randint(18, 44))
        draw.line([(x, y), to], 255, 5)
        if random.random() < 0.3:
            draw.line([to, (to[0] + random.choice((-1, 1)) * random.randint(30, 80), to[1] + random.randint(20, 60))], 150, 3)
        x, y = to
    draw = ImageDraw.Draw(rain)
    for _ in range(1500):
        x, y, long = random.randint(0, 1400), random.randint(-60, 720), random.randint(16, 58)
        draw.line([(x, y), (x - long * 0.22, y + long)], random.randint(40, 150), random.choice((1, 2, 2)))
    bolt = flash.resize((640, 360), Image.LANCZOS)
    for layer, color in ((bolt.filter(ImageFilter.GaussianBlur(40)).point(lambda v: min(255, 9 * v)), "#5d78b0"), (bolt.filter(ImageFilter.GaussianBlur(3)), "#9fb8ff"), (bolt, "#f4f7ff"), (rain.resize((640, 360), Image.LANCZOS), "#a9bbd6")):
        night = ImageChops.screen(night, Image.composite(Image.new("RGB", night.size, color), Image.new("RGB", night.size), layer))
    night.save(f"{MODS}rainy-night/preview.jpg", quality=88)


if __name__ == "__main__":
    for folder in ("three-old-plans/Mazes", "rainy-night/Sounds", "moonlit-library/Looks"):
        os.makedirs(MODS + folder, exist_ok=True)
    asked = sys.argv[1:] or ["mazes", "sounds", "looks", "previews"]
    if "mazes" in asked:
        rota(), cochlea(), claustrum()
    if "sounds" in asked:
        sys.argv[1:] = [MODS + "rainy-night/Sounds"]
        night(), leaks()
    if "looks" in asked:
        looks()
    if "previews" in asked:
        previews()
