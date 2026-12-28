# Mods for Labryothek

[Deutsch](LIESMICH.md)

A mod is a ZIP with mazes, sounds, pictures, models or a new interface for [Labryothek](../README.md). Players install it in the game under **Mods**, on a PC and on a phone.
There is no code in a mod: you do not have to be a programmer to make one, and nobody has to be afraid of installing it.

| Kind | What you can change | What you need |
|---|---|---|
| Mazes | adds mazes of your own to Play > Custom | the Level Builder of the game |
| Interface | the colours, buttons, pages, map, font and mouse pointer | a text editor; for buttons and pointer a program for pictures |
| Sound | the room, music, steps, doors, the ghost | a program for sounds, such as Audacity |
| Look | wood, stone, leather, cloth, paintings, the ghost, the player, the torch, the furniture | a program for pictures, such as Krita or GIMP; for models Blender |

One mod can have all of it.

## Your first mod

You need a PC for this. Mods you make there run on phones as well.

1. In the game choose **Mods > Open folder**. This is `Documents/Labryothek/Mods`.
2. Take one of our mods as a template and unpack it there into a folder of its own:
   [Three Old Plans](https://labryothek.yfserver.de/mods/three-old-plans-1.zip) (mazes),
   [Rainy Night](https://labryothek.yfserver.de/mods/rainy-night-1.zip) (sound),
   [Moonlit Library](https://labryothek.yfserver.de/mods/moonlit-library-1.zip) (look) or, for an interface, one of the folders [here](.), such as [Blueprint](blueprint).
3. Open `mod.json` with a text editor and give the mod its own `id`, `name` and `author`.
4. Put your files in the place of those of the template.
5. Go back to the game: **Mods > Installed** shows your mod, and what is wrong with it if the game cannot use it.
   Mazes are there at once, everything else after **Restart now**.

## What is in it

```
my-first-mod/
  mod.json                      what it is called
  preview.jpg                   its picture in the list, or preview.png: 16:9, best 640 x 360
  Mazes/Old Mill.json           a maze; the name of the file is its name in the game
  Sounds/door_open.wav          the other files take the place of the game's own with the same name
  Looks/dark_wood_color.png
  Pictures/gemaelde.jpg
  Figures/geist.glb
  Interface/interface.json      the colours of the interface; see below
  README.txt                    if you like: notes, and where things are from
```

Only the files you want to change have to be there. What the game has no use for is named under **Mods > Installed**, so you notice a wrong name.

`mod.json`:

```json
{
  "format": 1,
  "id": "my-first-mod",
  "name": "My First Mod",
  "version": 1,
  "author": "Your name",
  "text": {
    "en": "One or two sentences about it.",
    "de": "Ein oder zwei Sätze dazu."
  }
}
```

- `format`: 1, or 2 if there is an `Interface/` in it. Versions of the game before 1.10 do not know those.
- `id`: 5 to 40 small letters, digits or hyphens. It stays the same forever, the game knows your mod by it.
- `name`, `author`: up to 40 letters. Any name will do as the author, it does not have to be your real one.
- `version`: a whole number. Make it higher with every change you publish: that is how the game finds updates.
- `text`: up to 300 letters for each language: `en`, `de`, `es`, `fr`, `pt`, `ru`, `zh`. English is shown to those whose language is missing.

## Mazes

Build a maze in the **Level Builder** and save it: the file is then in `Documents/Labryothek`. Copy it into `Mazes/`. It has to have a start, a golden book that can be reached, and a key for every door; the Level Builder says what is missing.
These mazes are played alone. **Together** knows only the mazes the game makes itself.

## Interface

`Interface/interface.json` has the colours and shapes of everything that is written on the screen. [The one of the game](../Labryothek/Interface/interface.json) names them all and says what they are for. Yours needs only what it changes:

```json
{
  "text": "#eaf2ff",
  "button": "#0d3470e6",
  "corners": 0,
  "letters": "Bahnschrift, sans-serif-condensed"
}
```

- Colours are `#rrggbb`, with two more digits if something shall shine through.
- `shade` is what darkens the library behind the menus, so that `text` can be read. With a light one the text has to be dark; [Case File](case-file) does that.
- `letters` are fonts of the player's computer; the first one it has is taken, and if it has none of them, the font of the game. Android knows `sans-serif`, `sans-serif-condensed`, `serif`, `monospace`, `serif-monospace` and `cursive`.
- `corners`, `edge` and `slant` give the buttons their shape, `paper_ornaments` and `paper_grid` the pages, `saturation` takes the colours out of the maze, and `pixels` makes the pages, the map and the claws of the ghost coarse.

Besides, there may be in `Interface/`:

| File | What it is |
|---|---|
| `letters.ttf` | a font of your own: plain TrueType, neither variable nor coloured. What it has no letters for, Russian and Chinese for example, comes from other fonts |
| `button.png`, `button_hover.png`, `button_pressed.png` | pictures of the buttons, from 8 x 8 to 512 x 512: as they are, under the pointer, and pressed or switched on. `slice` pixels on each side keep their size, the middle repeats. They stand behind larger things as well, such as the cards of the mazes; the chosen card gets `button_hover` |
| `pointer.png` | the mouse pointer, square, from 16 x 16 to 128 x 128. `pointer_x` and `pointer_y` say where its tip is |

The cards of the mazes (`Pictures/maze0.png` and so on) keep the colours of the game until you bring your own. Only one mod with an interface is on at a time: switching one on switches the other off.
Look at every page once, also in a language with long words such as German, and on a phone if you can.

## Sounds

The originals are in [Labryothek/Sounds](../Labryothek/Sounds). Listen to them first and make yours about as loud. The game changes the pitch of many of them a little each time.

| File | When it is heard |
|---|---|
| `room.wav` | always: the library at night. Loops, so its end has to fit its beginning |
| `menu_music.ogg` | in the main menu (the only Ogg Vorbis file, all others are WAV) |
| `step_walk1` to `5`, `step_sneak1` to `5`, `step_run1` to `5` | your steps |
| `ghost_step1` to `3`, `ghost_crack1` to `4`, `ghost_scream`, `ghost_jumpscare` | the ghost: walking, moving its joints, having seen you, having you |
| `ghost_breath`, `ghost_whisper` | the ghost is near. Both loop |
| `heartbeat` | your heart, when the ghost is close. Loops |
| `door_open`, `door_locked`, `door_unlock`, `wardrobe_open`, `wardrobe_close` | doors and wardrobes |
| `shelf_move`, `book_slide`, `book_fall1` to `3`, `bump` | a bookcase moves, books, running against something |
| `torch_light`, `torch_out`, `key_found` | the torch, a key |
| `goal_hum` (loops), `goal_found`, `victory` | the golden book |
| `creak1` to `3`, `splash1` to `3`, `drip1` to `3` | boards in the attic, water in the cellar |
| `menu_hover`, `menu_click`, `logo_writing`, `logo_thread` | the menu, and the logos at the start |

## Looks

**Surfaces** ([Labryothek/Looks](../Labryothek/Looks)) are square and repeat, so their edges have to fit each other. For each there is the picture `_color`, the relief `_normal` (OpenGL) and `_surface`: shade of the hollows in red, roughness in green. If you only change the colour, `_color` is enough.

| File | Where it is |
|---|---|
| `dark_wood` | bookcases, beams, wooden floors, doors |
| `calm_wood_color` | panelling, boards, handrails. It is grey, the game adds the colour of the wood |
| `stone_tiles_02` | walls and floors of stone; with `_height` for their depth |
| `leather_red_03`, `velour_velvet` | armchairs; couches and table cloths (grey as well) |
| `GothicCabinet_01.glb`, `marble_bust_01.glb`, `vintage_grandfather_clock_01.glb` | cabinet, bust and clock |

**Pictures** ([Labryothek/Pictures](../Labryothek/Pictures)) keep the proportions of the original:

| File | What it is |
|---|---|
| `gemaelde` | the paintings on the walls: a sheet with four times three of them |
| `folio` | the pages of the book on the lectern |
| `laden_kerze1`, `laden_kerze2`, `laden_mond`, `laden_tinte` | the loading screen: lit by the candle in two moments, lit by the moon, and what the ink writes |
| `key_gold`, `key_blue`, `key_purple` | your keys at the edge of the screen |
| `maze0` to `2`, `tower0` to `2`, `tool_...` | the cards under Play, the tools of the Level Builder |

A picture may be a PNG, JPEG or WebP, whatever the original is.

**Models** ([Labryothek/Figures](../Labryothek/Figures)): `geist.glb` (the ghost), `spielfigur.glb` (the player), `fackel.glb` (the torch), `einrichtung.glb` (all the furniture).
In Blender choose File > Import > glTF 2.0 for the original, change it, and File > Export > glTF 2.0 with the settings as they are. Change shapes and colours as you like, but keep the names of objects, bones and moves, and with furniture and scans those of the materials: the game looks for them.

## Limits

They keep the game running on phones.

| | |
|---|---|
| ZIP | up to 100 MB and 300 files |
| Pictures | up to 2048 x 2048; phones show surfaces with 1024 x 1024, so that is enough for most |
| Preview | up to 1 MB |
| Fonts | up to 16 MB |
| Sounds | up to 3 minutes and 24 MB; WAV as 16 bit PCM, one or two channels, up to 96000 Hz |
| Models | up to 40 MB, with up to 24 pictures inside |

## What you may use

- What you have made yourself.
- What others allow everybody to use, such as CC0. If a licence asks for a name, as CC BY does, write it into `README.txt` in the ZIP. With fonts look for the SIL Open Font License, and put its text into the ZIP as `LICENSE.txt`.
- The sounds, surfaces, pictures and models of Labryothek: you may change them and pass them on in mods for Labryothek that cost nothing. For anything else please ask first. This does not include the steps (`step_...`): they are recordings whose author is not known any more, so make your own or leave them out.

Music from the radio, characters from films and files from other games are not yours, even if you changed them.

## Into the list

1. Test it in your own game. Nothing may be red under **Mods > Installed**.
2. Pack the folder as a ZIP.
3. [Submit it](https://github.com/YannikFroehlich/Labryothek-Godot/issues/new?template=mod.yml) on GitHub and attach the ZIP there.

Every mod is looked at before it gets on the list. It has to work, to be yours to pass on, and to be fit for everybody who may play the game: no hatred, nothing sexual, no advertising, nothing about real people.
For an update raise `version` and submit it again from the same account. If you want your mod taken off the list, or if one of the others is yours, say so in an [issue](https://github.com/YannikFroehlich/Labryothek-Godot/issues), and it is taken off. Players who have it already keep it.

## Not possible

Code, other rules, and chapters of the story cannot be in a mod.

## For whoever runs the list

`Mods/Tool` looks at mods as the game does, and besides builds their mazes and complains about every file the game has no use for:

```
dotnet run --project Mods/Tool -- <folder or ZIP>
```

Then install the ZIP in a game of your own (put it into `Documents/Labryothek/Mods`), look at it and listen to it. With `--to` the mod goes on the list: into a folder, or with ssh onto a server. It is packed anew on the way, so nothing gets there that was not looked at.

```
dotnet run --project Mods/Tool -- <folder or ZIP> --to <server>:<folder>
```

The folder is `mods` beside `Relay/compose.yaml`. To take a mod off the list, there:

```
jq 'del(.mods[] | select(.id == "the-id"))' index.json > new && mv new index.json && rm the-id-*
```

Copies may be left in the cache of the tunnel for a day, but the game shows only what is in `index.json`.
The mods in this folder are made by `python tools/make_mods.py` (mazes, sound, look) and `python tools/make_interface_mods.py` (the seven with an interface); `tools/check_mods.sh` plays through everything about mods with them.
