"""Makes the seven mods in Mods/ that change the interface: colours, buttons, pointers, sounds, a font.
Python with Pillow, run from the root of the repository: python tools/make_interface_mods.py [names of mods]
With "--game <Godot .NET exe> <folder>" the game then draws its example mazes in the colours of each mod and takes pictures of its whole interface into that folder (needs a graphics card).
The previews are made of these."""
import json, math, os, random, shutil, subprocess, sys
from PIL import Image, ImageChops, ImageDraw, ImageFilter
import make_room_sounds as sounds, pixel_font
from make_room_sounds import hall, ring, rustle, silence

GAME, MODS = "Labryothek/", "Mods/"
CLEAR = (0, 0, 0, 0)


def color(text):
    text = text.lstrip("#")
    return tuple(int(text[i:i + 2], 16) for i in range(0, len(text), 2)) + ((255,) if len(text) == 6 else ())


def smooth(size, draw, much=4):
    """Drawn larger, then made smaller: soft edges."""
    image = Image.new("RGBA", (size * much, size * much), CLEAR)
    draw(ImageDraw.Draw(image), much)
    return image.resize((size, size), Image.LANCZOS)


def outlined(shape, size, fill, edge, wide=2.0, light=None):
    """A pointer: a shape of points with an edge around it."""
    def draw(pen, much):
        points = [(x * much, y * much) for x, y in shape]
        pen.line(points + points[:2], edge, round(2 * wide * much), "curve")
        pen.polygon(points, fill)
        if light:
            pen.line([(x * much, y * much) for x, y in light[0]], light[1], round(1.6 * much), "curve")
    return smooth(size, draw)


ARROW = [(3, 3), (3, 34), (10.5, 27), (16, 39), (21.5, 36.5), (16, 24.5), (26, 24)]


# ---- What the mods look like ----

def blueprint():
    """An architect's drawing: white lines on blue, squared paper, a crosshair."""
    def cross(pen, much):
        for edge, wide in (("#0a2350", 5), ("#ffffff", 2)):
            for a, b in ((2, 18), (30, 46)):
                pen.line([(a * much, 24 * much), (b * much, 24 * much)], edge, wide * much)
                pen.line([(24 * much, a * much), (24 * much, b * much)], edge, wide * much)
            pen.ellipse([(24 - 8) * much, (24 - 8) * much, (24 + 8) * much, (24 + 8) * much], None, edge, (wide + 1) * much // 2)
        pen.ellipse([22.6 * much, 22.6 * much, 25.4 * much, 25.4 * much], "#ffd166")
    tick, stamp = silence(0.2), silence(0.7)
    rustle(tick, 0.004, 0.05, 3400, 0.8, 0.5, 2.5)
    ring(tick, 0.004, ((2350, 0.5, 90),), 0.25)
    rustle(stamp, 0.004, 0.22, 2300, 0.6, 0.5, 2.2)  # a stroke along the ruler, which knocks on the table
    ring(stamp, 0.15, ((310, 1, 34), (742, 0.5, 48), (1390, 0.25, 70)), 0.7)
    return dict(
        name="Blueprint", colors=dict(
            text="#eaf2ff", accent="#ffd166", quiet="#9dbdf0", warning="#ffab91", shade="#061b45", board="#0b2a5b",
            button="#0d3470e6", button_edge="#9cc3ffb3", button_hover="#1a4c97", button_pressed="#e8f1ff", button_chosen="#ffffff", button_text="#e8f1ff", button_text_hover="#ffffff", button_text_pressed="#0b2a5b",
            button_accent="#ffd166", button_quiet="#a9c6f5", card="#1a4c97", corners=0, groove="#071d45", slider="#5f93e0", slider_hover="#8fb6f2", knob="#2a63b3", field="#071d45", field_text="#eaf2ff",
            paper="#1c4f96", paper_dark="#154384", paper_frame="#cfe0ff", paper_ornaments=0, paper_grid=20, seal="#c9472b", glory="#5fa0ff", ink="#f2f7ff", ink_title="#ffffff", ink_accent="#ffd166", ink_soft="#c5d8f7", ink_quiet="#a9c6f5",
            hud_text="#eaf2ff", panel="#0b2a5bd9", panel_edge="#9cc3ff99", key="#eaf2ff", key_edge="#7fa6e0", key_text="#0b2a5b", key_lit="#ffb703", touch="#0b2a5b",
            notice="#0b2a5be6", notice_edge="#cfe0ff", notice_text="#ffffff", notice_quiet="#a9c6f5", caught="#ffffff", caught_quiet="#a9c6f5", claws="#4d8dff", loading="#cfe0ff",
            map_ground="#0b2a5b", map_edge="#cfe0ff", map_floor="#1c4f96", map_hall="#2a63b3", map_wall="#0b2a5b", map_rim="#eaf2ff", map_hint="#ffd166", map_you="#ffffff", map_north="#ffd166",
            letters="Bahnschrift, sans-serif-condensed", pointer_x=24, pointer_y=24),
        text=dict(en="White lines on blue paper: menus, map and pages as if an architect had drawn them.", de="Weiße Linien auf blauem Papier: Menüs, Karte und Seiten wie vom Architekten gezeichnet.",
                  es="Líneas blancas sobre papel azul: menús, mapa y páginas como trazados por un arquitecto.", fr="Des lignes blanches sur papier bleu : menus, carte et pages comme tracés par un architecte.",
                  pt="Linhas brancas em papel azul: menus, mapa e páginas como desenhados por um arquiteto.", ru="Белые линии на синей бумаге: меню, карта и страницы словно начерчены архитектором.", zh="蓝纸白线：菜单、地图和书页仿佛出自建筑师之手。"),
        pictures=dict(pointer=smooth(48, cross)), sounds=dict(menu_hover=([tick], -26), menu_click=([hall(stamp, 0.4, 1.2)], -19)))


def chunky(picture, small, colors=0):
    """In few large pixels, and of few colours if asked for."""
    wide, high = picture.size
    tiny = picture.convert("RGBA").resize((small, round(small * high / wide)), Image.BOX)
    if colors:
        solid = tiny.getchannel("A").point(lambda a: 255 if a > 110 else 0)
        tiny = tiny.convert("RGB").quantize(colors, dither=Image.Dither.NONE).convert("RGB")
        if picture.mode == "RGBA":
            tiny.putalpha(solid)
    return tiny.convert("RGBA").resize((wide, high), Image.NEAREST)


def pixels(rows, colors, size=4):
    image = Image.new("RGBA", (len(rows[0]), len(rows)), CLEAR)
    for y, row in enumerate(rows):
        for x, one in enumerate(row):
            if one in colors:
                image.putpixel((x, y), color(colors[one]))
    return image.resize((image.width * size, image.height * size), Image.NEAREST)


def beeps(notes, seconds, gain=0.5, duty=0.5, rate=sounds.RATE):
    """What an old sound chip can do: square waves of (when, for how long, pitch), in 15 steps of loudness."""
    x = silence(seconds)
    for start, long, pitch in notes:
        first, n = int(start * rate), int(long * rate)
        for i in range(min(n, len(x) - first)):
            x[first + i] += gain * math.ceil(15 * (1 - i / n)) / 15 * (1 if i * pitch / rate % 1 < duty else -1)
    return x


def eight_bit():
    """A home computer: large pixels, square waves, a font of its own."""
    def button(fill, light, dark, edge):
        rows = ["." + "e" * 14 + "."] + ["e" + "l" * 13 + "de"] + ["e" + "l" + "f" * 12 + "de"] * 12 + ["e" + "l" + "d" * 13 + "e"] + ["." + "e" * 14 + "."]
        return pixels(rows, dict(e=edge, l=light, d=dark, f=fill))
    arrow = ["#...........", "##..........", "#o#.........", "#oo#........", "#ooo#.......", "#oooo#......", "#ooooo#.....", "#oooooo#....", "#ooo####....", "#o#oo#......", "##.#oo#.....", "....##......"]
    C, D, E, F, G, A = 523.25, 587.33, 659.26, 698.46, 783.99, 880
    song = [(0, 0.12, G), (0.13, 0.12, G), (0.26, 0.12, G), (0.39, 0.34, 2 * C), (0.76, 0.34, 2 * D), (1.13, 0.12, 2 * E), (1.26, 0.12, 2 * D), (1.39, 0.12, 2 * E), (1.52, 0.9, 2 * G)]
    bass = [(0.39 + i * 0.19, 0.16, f / 2) for i, f in enumerate((C, G, D, A, C, G, C, G, C))]
    return dict(
        name="8-Bit Library", colors=dict(
            text="#f6f1ff", accent="#ffb62e", quiet="#a7a0dc", warning="#ff7a9c", shade="#100e24", board="#14122b",
            button="#2b2458", button_edge="#8a84b8", button_hover="#4a3a8c", button_pressed="#ffb62e", button_chosen="#ffcf6b", button_text="#f6f1ff", button_text_hover="#ffffff", button_text_pressed="#14122b",
            button_accent="#ffb62e", button_quiet="#a7a0dc", card="#4a3a8c", corners=0, edge=4, slice=16, groove="#14122b", slider="#e0417f", slider_hover="#ff6fa3", knob="#e0417f", field="#100e24", field_text="#f6f1ff",
            paper="#f6f1ff", paper_dark="#d8d0f0", paper_frame="#4a3a8c", paper_ornaments=0, seal="#e0417f", glory="#e0417f", ink="#14122b", ink_title="#d02468", ink_accent="#0b7a57", ink_soft="#4a3a8c", ink_quiet="#6f66a8",
            hud_text="#f6f1ff", panel="#14122be6", panel_edge="#8a84b8", key="#f6f1ff", key_edge="#8a84b8", key_text="#14122b", key_lit="#ffb62e", touch="#14122b",
            notice="#14122bf0", notice_edge="#4de0a8", notice_text="#ffffff", notice_quiet="#4de0a8", caught="#ffffff", caught_quiet="#ff6fa3", claws="#ff2c6a", loading="#4de0a8",
            map_ground="#14122b", map_edge="#f6f1ff", map_floor="#5b4bb0", map_hall="#7a68d8", map_wall="#14122b", map_rim="#3a2f78", map_hint="#4de0a8", map_you="#ffffff", map_north="#ffb62e", pixels=4),
        text=dict(en="Fat pixels, a font of its own, bleeps, and a pointer from the home computers of old.", de="Dicke Pixel, eigene Schrift, Piepser und ein Mauszeiger wie aus der Zeit der Heimcomputer.",
                  es="Píxeles gordos, letra propia, pitidos y un puntero de la época de los primeros ordenadores.", fr="De gros pixels, sa propre police, des bips et un curseur du temps des premiers ordinateurs.",
                  pt="Pixels enormes, letra própria, bipes e um ponteiro do tempo dos primeiros computadores.", ru="Крупные пиксели, свой шрифт, писк и указатель из эпохи домашних компьютеров.", zh="粗大的像素、自制字体、哔哔声和来自家用电脑时代的鼠标指针。"),
        pictures=dict(pointer=pixels(arrow, {"#": "#14122b", "o": "#ffffff"}), button=button("#2b2458", "#5a4c9e", "#1c1740", "#8a84b8"), button_hover=button("#4a3a8c", "#7a68d8", "#2b2458", "#ffb62e"), button_pressed=button("#ffb62e", "#ffe3a3", "#d0831a", "#f6f1ff")),
        others={**{f"key_{k}": lambda k=k: chunky(Image.open(f"{GAME}Pictures/key_{k}.png"), 32, 8) for k in ("gold", "blue", "purple")},
                **{f"laden_{k}": lambda k=k: chunky(Image.open(f"{GAME}Pictures/laden_{k}.webp"), 320, 0 if k == "tinte" else 48) for k in ("kerze1", "kerze2", "mond", "tinte")}},
        mazes=lambda picture: chunky(picture, picture.width // 4),
        sounds=dict(menu_hover=([beeps([(0, 0.035, 1318)], 0.12)], -29), menu_click=([beeps([(0, 0.05, 659), (0.05, 0.09, 988)], 0.25)], -23), key_found=([beeps([(0.07 * i, 0.1, f) for i, f in enumerate((C, E, G, 2 * C, 2 * E))] + [(0.35, 0.4, 2 * G)], 0.9)], -17),
                    goal_found=([beeps([(0.11 * i, 0.16, f) for i, f in enumerate((G, 2 * C, 2 * E, 2 * G, 2 * E, 2 * G))], 1.1)], -18), victory=([[a + b for a, b in zip(beeps(song, 2.7), beeps(bass, 2.7, 0.35, 0.25))]], -16)),
        font=pixel_font.write)


def blood_moon():
    """Black and red, everything slants. The pointer is a claw."""
    beat = silence(1.3)
    for t, g in ((0.004, 1), (0.21, 0.6)):
        ring(beat, t, ((52, 1, 13), (78, 0.6, 18), (131, 0.25, 30)), g, 0.006)
        rustle(beat, t, 0.07, 190, 0.8, 1.4 * g, 2)
    scrape = silence(0.4)
    rustle(scrape, 0.004, 0.16, 900, 2.5, 0.8, 1.6)
    rustle(scrape, 0.03, 0.12, 2900, 3, 0.3, 1.4)
    claw = [(3, 3), (13, 8), (24, 17), (32, 28), (36, 40), (30, 43), (24, 38), (17, 28), (9, 15)]
    return dict(
        name="Blood Moon", colors=dict(
            text="#f3dcd6", accent="#ff4a3a", quiet="#b8766c", warning="#ffb08a", shade="#0d0002", board="#140405",
            button="#1c0507e6", button_edge="#8a2320b3", button_hover="#4a0c0f", button_pressed="#941516", button_chosen="#b51d1d", button_text="#f3dcd6", button_text_hover="#ffffff", button_text_pressed="#fff1ec",
            button_accent="#ff6a58", button_quiet="#b8766c", card="#4a0c0f", corners=0, slant=0.22, groove="#0d0203", slider="#941516", slider_hover="#c92a22", knob="#b51d1d", field="#0d0203d0", field_text="#f3dcd6",
            paper="#3a1012", paper_dark="#1d0708", paper_frame="#c0392b", seal="#a80f12", glory="#ff2f1c", ink="#f3dcd6", ink_title="#ff5a48", ink_accent="#ffb08a", ink_soft="#d8a79d", ink_quiet="#b8766c",
            hud_text="#f3dcd6", panel="#140405d0", panel_edge="#c0392b73", key="#f0d3cb", key_edge="#8a2320", key_text="#2a0709", key_lit="#ff4a3a", touch="#1c0507",
            notice="#140405e6", notice_edge="#c0392b", notice_text="#ffe9e3", notice_quiet="#d8867a", caught="#ffe9e3", caught_quiet="#ff6a58", claws="#ff1408", loading="#e88a7c",
            map_ground="#0d0203", map_edge="#c0392b", map_floor="#8a3a34", map_hall="#b05048", map_wall="#140405", map_rim="#4a1214", map_hint="#ffd9a0", map_you="#ffffff", map_north="#ff4a3a", pointer_x=3, pointer_y=3),
        text=dict(en="Black and red, sharp and slanted. Even the moonlight on the book has turned red.", de="Schwarz und Rot, scharf und schräg. Sogar das Mondlicht auf dem Buch ist rot geworden.",
                  es="Negro y rojo, afilado e inclinado. Hasta la luz de la luna sobre el libro se ha vuelto roja.", fr="Noir et rouge, tranchant et penché. Même le clair de lune sur le livre a viré au rouge.",
                  pt="Preto e vermelho, afiado e inclinado. Até o luar sobre o livro ficou vermelho.", ru="Чёрное и красное, острое и наклонное. Даже лунный свет на книге стал красным.", zh="黑与红，锋利而倾斜。就连照在书上的月光也变成了红色。"),
        pictures=dict(pointer=outlined(claw, 48, "#e8d3c4", "#3a0608", 1.6, ([(8, 8), (19, 18), (27, 30), (31, 39)], "#a80f12"))),
        others=dict(laden_mond=lambda: tinted("laden_mond", (2.3, 0.35, 0.28))),
        sounds=dict(menu_hover=([scrape], -28), menu_click=([hall(beat, 0.5, 1.6)], -17)))


def tinted(name, parts):
    picture = Image.open(f"{GAME}Pictures/{name}.webp").convert("L")
    return Image.merge("RGB", [picture.point(lambda light, part=part: min(255, round(light * part))) for part in parts])


def frosted(fill, ice, much, seed):
    """A pane of ice: a rim of frost all round, thicker above, where small icicles hang from it. Its sides repeat."""
    rand = random.Random(seed)
    wide, high, cut = 144, 96, 24
    waves = {side: [(k, rand.random() * math.tau, rand.uniform(0.4, 1) / k ** 0.5) for k in (1, 2, 3, 5, 8, 13)] for side in "abcd"}
    def rough(side, at, long):
        return 0.5 + 0.5 * math.sin(2.2 * sum(g * math.sin(math.tau * k * at / long + p) for k, p, g in waves[side]) / 2)
    image = Image.new("RGBA", (wide, high))
    middle, tall = wide - 2 * cut, high - 2 * cut
    for y in range(high):
        for x in range(wide):
            above = 4 + much * (3 + 5 * rough("a", x - cut, middle)) + much * 12 * max(0, rough("b", 3 * (x - cut), middle) - 0.72) / 0.28 * (0.4 + 0.6 * rough("c", x - cut, middle))
            away = max(above - y, 2 + much * 3 * rough("b", x - cut, middle) - (high - 1 - y), 2 + much * 3 * rough("c", y - cut, tall) - x, 2 + much * 3 * rough("d", y - cut, tall) - (wide - 1 - x))
            round_ = min(x, wide - 1 - x) + min(y, high - 1 - y)  # cut corners
            frost = max(0, min(1, 0.5 + away / 2.5)) * (0.78 + 0.22 * rand.random())
            if rand.random() < 0.02 * much:
                frost = max(frost, 0.28)  # single crystals
            base, white = color(fill), color(ice)
            image.putpixel((x, y), tuple(round(a + (b - a) * frost) for a, b in zip(base, white)) if round_ > 3 else CLEAR)
    return image


def frozen_archive():
    """Everything under ice."""
    random.seed(4)
    ping, crack = silence(0.8), silence(1.8)
    ring(ping, 0.004, ((3140, 1, 16), (5210, 0.4, 26), (7730, 0.2, 40)), 0.3)
    ring(crack, 0.004, ((1870, 1, 7), (3020, 0.7, 10), (4660, 0.4, 15), (6900, 0.2, 24)), 0.35)
    for t in (0.0, 0.021, 0.05, 0.064, 0.12, 0.19):
        rustle(crack, 0.004 + t, 0.016, random.uniform(3200, 7000), 1.2, 1.5, 3)
        ring(crack, 0.02 + t, ((random.uniform(4200, 7600), 1, 34),), 0.07)
    shard = [(3, 3), (15, 9), (29, 24), (42, 43), (36, 45), (19, 34), (8, 17)]
    return dict(
        name="Frozen Archive", colors=dict(
            text="#eefaff", accent="#8fe3ff", quiet="#93b9cd", warning="#ffc2b8", shade="#04131f", board="#0a2230",
            button="#123c55d9", button_edge="#bfe9fb99", button_hover="#1f6386", button_pressed="#a9e2f7", button_chosen="#cdf0fd", button_text="#f2fbff", button_text_hover="#ffffff", button_text_pressed="#0b3247",
            button_accent="#a5ebff", button_quiet="#a8cbdb", card="#1f6386", corners=9, slice=24, groove="#06202e", slider="#4fa9cc", slider_hover="#8fe3ff", knob="#3a8fb5", field="#06202ed0", field_text="#eefaff",
            paper="#eaf6fd", paper_dark="#b9dbec", paper_frame="#4d9cc4", seal="#2478ab", glory="#7fd4ff", ink="#143b50", ink_title="#0a628a", ink_accent="#0a7fae", ink_soft="#38647c", ink_quiet="#5f8ba3",
            hud_text="#eefaff", panel="#0a2230cc", panel_edge="#bfe9fb80", key="#effaff", key_edge="#7fb4cc", key_text="#0b3247", key_lit="#3fc3f0", touch="#0a2230",
            notice="#0a2230de", notice_edge="#bfe9fb", notice_text="#ffffff", notice_quiet="#a9d6ea", caught="#ffffff", caught_quiet="#8fe3ff", claws="#3aa8e8", loading="#c4e9f8",
            map_ground="#071a27", map_edge="#cdeefb", map_floor="#7fb2ca", map_hall="#b3dcec", map_wall="#0c2a3b", map_rim="#f4fcff", map_hint="#fff2a8", map_you="#ffffff", map_north="#ff9aa2", pointer_x=3, pointer_y=3),
        text=dict(en="Frost on every button, snow along the walls of the map, and ice that rings when you click.", de="Reif auf jedem Knopf, Schnee an den Wänden der Karte und Eis, das beim Klicken klingt.",
                  es="Escarcha en cada botón, nieve junto a los muros del mapa y hielo que suena al pulsar.", fr="Du givre sur chaque bouton, de la neige le long des murs de la carte et de la glace qui tinte à chaque clic.",
                  pt="Geada em cada botão, neve ao longo das paredes do mapa e gelo que tilinta a cada clique.", ru="Иней на каждой кнопке, снег вдоль стен на карте и лёд, звенящий при нажатии.", zh="每个按钮都结了霜，地图的墙边积着雪，点击时冰块叮当作响。"),
        pictures=dict(pointer=outlined(shard, 48, "#d3f2fdf0", "#1c5f80", 1.6, ([(7, 7), (20, 22), (38, 43)], "#ffffff")), button=frosted("#123c55e0", "#eefaffe8", 0.8, 2), button_hover=frosted("#1f6386f0", "#fafeffff", 1, 2), button_pressed=frosted("#9fdcf4ff", "#ffffffff", 1, 2)),
        others=dict(laden_mond=lambda: tinted("laden_mond", (0.75, 1.25, 1.75))),
        sounds=dict(menu_hover=([ping], -29), menu_click=([hall(crack, 0.5, 2.0)], -20)))


def case_file():
    """An investigation: the only light interface. Typewriter, red stamp, magnifying glass."""
    def lens(pen, much):
        at = lambda *all_: [v * much for v in all_]
        pen.line(at(36, 36, 56, 56), "#2b241a", 11 * much)
        pen.ellipse(at(51, 51, 61, 61), "#2b241a")
        pen.line(at(38, 38, 55, 55), "#7a4a22", 6 * much)
        pen.ellipse(at(3, 3, 43, 43), "#ffffff30", "#2b241a", 5 * much)
        pen.ellipse(at(5, 5, 41, 41), None, "#c9a24a", 2 * much)
        pen.arc(at(10, 10, 36, 36), 190, 250, "#ffffffd0", 2 * much)
        pen.ellipse(at(22, 22, 24, 24), "#a3231b")
    tap, strike = silence(0.15), silence(0.9)
    rustle(tap, 0.003, 0.03, 2100, 1, 0.7, 3)
    ring(tap, 0.003, ((980, 0.5, 110), (2650, 0.4, 130)), 0.4)
    for t, g in ((0.003, 1), (0.055, 0.45)):  # the type strikes, the carriage moves on
        rustle(strike, t, 0.04, 1500, 0.8, 1.2 * g, 3)
        ring(strike, t, ((210, 1, 60), (870, 0.6, 85), (2240, 0.5, 100), (3900, 0.25, 130)), 0.8 * g)
    ring(strike, 0.09, ((2093, 1, 7), (4210, 0.35, 11), (6300, 0.12, 18)), 0.05)
    return dict(
        name="Case File", colors=dict(
            text="#2b241a", accent="#a3231b", quiet="#6b5a3a", warning="#a3231b", shade="#dccba6", board="#dccba6",
            button="#fbf5e4", button_edge="#8a7a58", button_hover="#ffffff", button_pressed="#a3231b", button_chosen="#b93127", button_text="#2b241a", button_text_hover="#a3231b", button_text_pressed="#fff6e6",
            button_accent="#a3231b", button_quiet="#6b5a3a", card="#fff0bd", corners=2, groove="#b8a67c", slider="#a3231b", slider_hover="#c9372c", knob="#a3231b", field="#fffdf3", field_text="#2b241a",
            paper="#fbf7ea", paper_dark="#ebe0c6", paper_frame="#8a7a58", paper_ornaments=0, seal="#a3231b", glory="#e8c88a", ink="#221d15", ink_title="#a3231b", ink_accent="#a3231b", ink_soft="#4f442f", ink_quiet="#7a6a4c",
            hud_text="#f7efda", panel="#2b241ae0", panel_edge="#dccba680", key="#fbf5e4", key_edge="#8a7a58", key_text="#2b241a", key_lit="#c9372c", touch="#2b241a",
            notice="#f7ecd0f2", notice_edge="#a3231b", notice_text="#2b241a", notice_quiet="#7a3a22", caught="#fbf5e4", caught_quiet="#e0806f", claws="#e0201a", loading="#f0dfb6",
            map_ground="#efe4c6", map_edge="#6b5a3a", map_floor="#fffaf0", map_hall="#ffefc0", map_wall="#b7a47a", map_rim="#2b241a", map_hint="#d9574c", map_you="#a3231b", map_north="#a3231b",
            letters="Courier New, monospace", pointer_x=23, pointer_y=23),
        text=dict(en="The library as an investigation: light paper, typewriter, red stamp and a magnifying glass.", de="Die Bibliothek als Ermittlungsakte: helles Papier, Schreibmaschine, roter Stempel und eine Lupe.",
                  es="La biblioteca como expediente: papel claro, máquina de escribir, sello rojo y una lupa.", fr="La bibliothèque comme une enquête : papier clair, machine à écrire, tampon rouge et une loupe.",
                  pt="A biblioteca como uma investigação: papel claro, máquina de escrever, carimbo vermelho e uma lupa.", ru="Библиотека как следственное дело: светлая бумага, пишущая машинка, красная печать и лупа.", zh="把图书馆当作一桩案件：浅色纸张、打字机、红色印章和一把放大镜。"),
        pictures=dict(pointer=smooth(64, lens)), sounds=dict(menu_hover=([tap], -26), menu_click=([hall(strike, 0.35, 1.0)], -18)))


def silent_film():
    """Title cards of the twenties, and the maze with hardly any colour."""
    def plate(fill, line, faint):
        def draw(pen, much):
            at = lambda *all_: [v * much for v in all_]
            pen.rectangle(at(1, 1, 94.9, 94.9), fill)
            pen.rectangle(at(2, 2, 93.9, 93.9), None, line, 2 * much)
            pen.line(at(20, 8, 76, 8), faint, much), pen.line(at(20, 88, 76, 88), faint, much), pen.line(at(8, 20, 8, 76), faint, much), pen.line(at(88, 20, 88, 76), faint, much)
            for x, y, a in ((8, 8, 0), (88, 8, 90), (88, 88, 180), (8, 88, 270)):  # the inner line gives way to the corners
                pen.arc(at(x - 12, y - 12, x + 12, y + 12), a, a + 90, faint, much)
                dx, dy = (1 if x < 48 else -1), (1 if y < 48 else -1)
                pen.polygon(at(x + 1.5 * dx, y - 1.5 * dy, x + 4.5 * dx, y + 1.5 * dy, x + 1.5 * dx, y + 4.5 * dy, x - 1.5 * dx, y + 1.5 * dy), faint)
        return smooth(96, draw)
    def hand(pen, much):  # as printers set it into old bills
        at = lambda *all_: [v * much for v in all_]
        for grow, fill in ((2, "#000000"), (0, "#f6f6f0")):
            box = lambda x, y, u, v, r: pen.rounded_rectangle(at(x - grow, y - grow, u + grow, v + grow), (r + grow) * much, fill)
            box(19, 3, 26, 34, 3.5), box(26, 17, 32, 34, 3), box(32, 19, 38, 34, 3), box(38, 22, 43.5, 36, 2.7), box(19, 26, 43.5, 44, 5)
            pen.polygon([(x * much, y * much) for x, y in ((8 - grow, 24 - grow), (13, 22 - grow), (22, 32), (22, 42 + grow), (17 - grow, 38))], fill)
            box(21, 48, 42, 56, 1.5)
        for x in (26, 32, 38):
            pen.line(at(x, 24, x, 33), "#000000", much)
        pen.ellipse(at(36, 51, 38.4, 53.4), "#000000")
    random.seed(12)
    tick, chord = silence(0.3), silence(2.2)
    for i in range(3):  # the claw of the projector
        rustle(tick, 0.004 + i * 0.055, 0.022, 1700, 1.4, 0.9, 3)
        ring(tick, 0.004 + i * 0.055, ((640, 0.6, 120), (1810, 0.3, 160)), 0.3)
    for f, g in ((130.8, 1), (196, 0.7), (311.1, 0.6), (392, 0.45)):  # a piano that has not been tuned for long
        for off in (0.998, 1.003):
            ring(chord, 0.004, [(f * off * k * (1 + 0.0004 * k * k), g / k ** 1.3, 1.6 + 0.9 * k) for k in range(1, 7)], 0.2, 0.003)
    rustle(chord, 0.003, 0.03, 900, 0.8, 0.5, 3)
    grey = {f"laden_{k}": lambda k=k: tinted(f"laden_{k}", (1.0, 0.98, 0.92)) for k in ("kerze1", "kerze2", "mond")}
    return dict(
        name="Silent Film", colors=dict(
            text="#f2f2ec", accent="#ffffff", quiet="#a3a39c", warning="#ffc9bd", shade="#000000", board="#0c0c0c",
            button="#0a0a0ae6", button_edge="#c8c8c0", button_hover="#2c2c2a", button_pressed="#e9e9e2", button_chosen="#ffffff", button_text="#f2f2ec", button_text_hover="#ffffff", button_text_pressed="#101010",
            button_accent="#ffffff", button_quiet="#a3a39c", card="#2c2c2a", corners=0, slice=22, groove="#161616", slider="#8c8c86", slider_hover="#d8d8d0", knob="#6a6a65", field="#161616", field_text="#f2f2ec",
            paper="#101010", paper_dark="#1c1c1b", paper_frame="#d8d8d0", seal="#4a4a47", glory="#d8d8d0", ink="#f2f2ec", ink_title="#ffffff", ink_accent="#ffffff", ink_soft="#c8c8c0", ink_quiet="#a3a39c",
            hud_text="#f2f2ec", panel="#0a0a0ad0", panel_edge="#d8d8d073", key="#f0f0ea", key_edge="#8c8c86", key_text="#101010", key_lit="#b8b8b0", touch="#101010",
            notice="#050505f2", notice_edge="#d8d8d0", notice_text="#ffffff", notice_quiet="#c8c8c0", caught="#ffffff", caught_quiet="#c8c8c0", claws="#d8d8d0", loading="#e4e4dc",
            map_ground="#0a0a0a", map_edge="#d8d8d0", map_floor="#8c8c86", map_hall="#b4b4ac", map_wall="#141414", map_rim="#3c3c3a", map_hint="#ffffff", map_you="#ffffff", map_north="#ffffff", saturation=0.12,
            letters="Palatino Linotype, serif", pointer_x=22, pointer_y=3),
        text=dict(en="The maze nearly without colour, menus like title cards, and the clatter of the projector.", de="Das Labyrinth fast ohne Farbe, Menüs wie Zwischentitel und das Rattern des Projektors.",
                  es="El laberinto casi sin color, menús como rótulos de cine mudo y el traqueteo del proyector.", fr="Le labyrinthe presque sans couleur, des menus comme des intertitres et le cliquetis du projecteur.",
                  pt="O labirinto quase sem cor, menus como letreiros do cinema mudo e o matraquear do projetor.", ru="Лабиринт почти без цвета, меню как титры немого кино и стрёкот проектора.", zh="几乎褪去色彩的迷宫、字幕卡般的菜单，还有放映机的咔嗒声。"),
        pictures=dict(pointer=smooth(60, hand), button=plate("#0a0a0ae6", "#c8c8c0", "#8c8c86"), button_hover=plate("#2c2c2af2", "#ffffff", "#c8c8c0"), button_pressed=plate("#e9e9e2", "#ffffff", "#55554f")),
        others=grey, sounds=dict(menu_hover=([tick], -28), menu_click=([hall(chord, 0.4, 1.8)], -18)))


def clear_view():
    """To be read easily: strong contrast, plain letters, a large pointer."""
    large = [(x * 1.9, y * 1.9) for x, y in ARROW]
    return dict(
        name="Clear View", colors=dict(
            text="#ffffff", accent="#ffd60a", quiet="#d6d6d6", warning="#ffb3a7", shade="#000000", board="#000000",
            button="#000000", button_edge="#ffffff", button_hover="#0a3d8f", button_pressed="#ffd60a", button_chosen="#ffe45c", button_text="#ffffff", button_text_hover="#ffffff", button_text_pressed="#000000",
            button_accent="#ffd60a", button_quiet="#e0e0e0", card="#0a3d8f", corners=5, edge=3, groove="#000000", slider="#ffd60a", slider_hover="#ffe45c", knob="#ffd60a", field="#2e2e2e", field_text="#ffffff",
            paper="#ffffff", paper_dark="#ffffff", paper_frame="#000000", paper_ornaments=0, seal="#b00020", glory="#ffd60a", ink="#000000", ink_title="#000000", ink_accent="#0a3d8f", ink_soft="#1a1a1a", ink_quiet="#333333",
            hud_text="#ffffff", panel="#000000f0", panel_edge="#ffffff", key="#ffffff", key_edge="#8c8c8c", key_text="#000000", key_lit="#ffd60a", touch="#000000",
            notice="#000000f5", notice_edge="#ffd60a", notice_text="#ffffff", notice_quiet="#ffd60a", caught="#ffffff", caught_quiet="#ffd60a", claws="#ff0000", loading="#ffffff",
            map_ground="#000000", map_edge="#ffffff", map_floor="#d8d8d8", map_hall="#ffffff", map_wall="#000000", map_rim="#5c5c5c", map_hint="#e07000", map_you="#ffd60a", map_north="#ffd60a",
            letters="Segoe UI, sans-serif", pointer_x=6, pointer_y=6),
        text=dict(en="Easy to read: plain letters, strong contrast, a map in black and white and a large pointer.", de="Gut lesbar: schlichte Schrift, starker Kontrast, Karte in Schwarz und Weiß und ein großer Mauszeiger.",
                  es="Fácil de leer: letra sencilla, mucho contraste, mapa en blanco y negro y un puntero grande.", fr="Facile à lire : lettres simples, fort contraste, carte en noir et blanc et grand curseur.",
                  pt="Fácil de ler: letras simples, contraste forte, mapa em preto e branco e um ponteiro grande.", ru="Легко читать: простые буквы, сильный контраст, чёрно-белая карта и большой указатель.", zh="清晰易读：简洁的字体、强烈的对比、黑白地图和大号指针。"),
        pictures=dict(pointer=outlined(large, 80, "#ffd60a", "#000000", 3)))


MADE = {"blueprint": blueprint, "eight-bit": eight_bit, "blood-moon": blood_moon, "frozen-archive": frozen_archive, "case-file": case_file, "silent-film": silent_film, "clear-view": clear_view}


# ---- Their files ----

def save(picture, path):
    """WebP for what is large and soft, otherwise a PNG."""
    if picture.mode == "RGB":
        picture.save(path + ".webp", quality=84, method=6)
    else:
        picture.save(path + ".png", optimize=True)


def write(name, mod):
    folder = MODS + name
    preview = [f for f in os.listdir(folder) if f.startswith("preview")] if os.path.isdir(folder) else []
    mazes = [f for f in os.listdir(f"{folder}/Pictures") if f[:4] in ("maze", "towe")] if os.path.isdir(f"{folder}/Pictures") else []
    kept = {f: open(f"{folder}/{f}", "rb").read() for f in preview + [f"Pictures/{m}" for m in mazes]}  # these come from the game
    shutil.rmtree(folder, ignore_errors=True)
    os.makedirs(folder + "/Interface")
    with open(folder + "/mod.json", "w", encoding="utf-8", newline="\n") as file:
        json.dump(dict(format=2, id=name, name=mod["name"], version=1, author="Labryothek", text=mod["text"]), file, indent=2, ensure_ascii=False)
        file.write("\n")
    with open(folder + "/Interface/interface.json", "w", encoding="utf-8", newline="\n") as file:
        json.dump(mod["colors"], file, indent=2)
        file.write("\n")
    for part, picture in mod["pictures"].items():
        picture.save(f"{folder}/Interface/{part}.png", optimize=True)
    if "font" in mod:
        mod["font"](folder + "/Interface/letters.ttf")
    if "others" in mod:
        os.makedirs(folder + "/Pictures", exist_ok=True)
        for part, make in mod["others"].items():
            save(make(), f"{folder}/Pictures/{part}")
    if "sounds" in mod:
        os.makedirs(folder + "/Sounds")
        sys.argv[1:] = [folder + "/Sounds"]
        for part, (ears, loudness) in mod["sounds"].items():
            sounds.write(part, ears, loudness)
    for path, content in kept.items():
        os.makedirs(os.path.dirname(f"{folder}/{path}") or folder, exist_ok=True)
        with open(f"{folder}/{path}", "wb") as file:
            file.write(content)


def from_game(godot, look, name, mod):
    """The mazes on the cards in the colours of the mod, and its preview."""
    folder, pictures = MODS + name, f"{MODS}{name}/Pictures"
    os.makedirs(pictures, exist_ok=True)
    for old in os.listdir(pictures):
        if old[:4] in ("maze", "towe"):
            os.remove(f"{pictures}/{old}")
    if not os.path.exists(folder + "/preview.jpg"):
        Image.new("RGB", (640, 360)).save(folder + "/preview.jpg")  # the game does not take it without one
    out = os.path.abspath(f"{look}/{name}")
    for asked in ([f"--examples={os.path.abspath(pictures)}"], ["--only=face", f"--face={name}", "--plan=any"]):
        for old in ("maps/Mods", "mods"):
            shutil.rmtree(f"{out}/{old}", ignore_errors=True)
        shutil.copytree(folder, f"{out}/maps/Mods/{name}")
        with open(f"{out}/game.log", "w") as log:
            subprocess.run(["sh", "tools/hidden.sh", godot, f"--check={out}", *asked], check=True, stdout=log, stderr=log, timeout=300)
        for maze in os.listdir(pictures) if len(asked) == 1 else ():
            if maze[:4] in ("maze", "towe"):
                picture = Image.open(f"{pictures}/{maze}").convert("RGBA")
                mod.get("mazes", lambda same: same)(picture).save(f"{pictures}/{maze}", optimize=True)
    preview(lambda part: Image.open(f"{out}/face_{part}.png").convert("RGB")).save(folder + "/preview.jpg", quality=88)


def preview(seen):
    """640 x 360: the menu, over it the page of the victory and the map."""
    sheet = seen("main").resize((640, 360), Image.LANCZOS)
    page = seen("victory").crop((388, 70, 1212, 730)).resize((330, 264), Image.LANCZOS)
    chart = seen("play")
    chart = chart.crop((1352, 14, 1588, 250)).resize((130, 130), Image.LANCZOS)
    for picture, at, shape in ((page, (292, 22), None), (chart, (494, 214), "round")):
        mask = Image.new("L", (picture.width * 4, picture.height * 4))
        pen = ImageDraw.Draw(mask)
        (pen.ellipse if shape else pen.rectangle)([16, 16, mask.width - 17, mask.height - 17] if shape else [0, 0, *mask.size], 255)
        mask = mask.resize(picture.size, Image.LANCZOS)
        shadow = Image.new("L", sheet.size)
        shadow.paste(mask, (at[0] + 3, at[1] + 6))
        sheet = Image.composite(Image.new("RGB", sheet.size), sheet, shadow.filter(ImageFilter.GaussianBlur(9)).point(lambda v: round(v * 0.75)))
        sheet.paste(picture, at, mask)
    return sheet


if __name__ == "__main__":
    asked = sys.argv[1:]
    game = asked[asked.index("--game") + 1:][:2] if "--game" in asked else None
    names = [n for n in asked if n in MADE] or list(MADE)
    for one in names:
        random.seed(one)  # the same noise every time
        mod = MADE[one]()
        write(one, mod)
        if game:
            from_game(*game, one, mod)
        print(one)
