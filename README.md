# Labryothek

A first-person maze game in a haunted library, made with **Godot 4.7 (.NET)** and C#. Find the golden book, find the keys to its
doors, keep your torch burning, and hide from the archivist who has been reading here for far too long.

- Every maze is new: winding corridors, furnished rooms and towers of three or four floors, in three difficulties
- Two ghosts: the archivist, who sees you, and Tilda, who is blind but hears everything
- A nightmare with both of them at once
- An observatory under a glass roof, and Balthasar in it: a man of brass who only moves while nobody looks at him
- Leave a maze in the middle and go on with it later, even after the game was closed
- A story in eight chapters, and 21 achievements
- A flooded cellar and a creaking attic; riddles with books that open a secret way
- Together: two players in one maze or through the whole story, in the same network or over the internet, with a sign to show each other something
- Subtitles for sounds with an arrow to where they come from, and larger texts
- Daily mazes that are the same for everybody, with a list of the best, map codes to play a maze again, and a diary of twelve pages to find
- A level builder for mazes of free shapes
- Mods: mazes, sounds, looks and whole interfaces made by others, installed and updated right in the game ([make your own](Mods/README.md))
- Seven languages, mouse and keyboard or controller

More pictures: [project page](https://yfserver.de/en/projects/labryothek/)

## Play

Download `Labryothek-Setup.exe` from the [latest release](https://github.com/YannikFroehlich/Labryothek-Godot/releases/latest): it installs the game for the current user, without admin rights.
Or take `Labryothek.exe` and just start it.

For phones and tablets (Android 7 or later, 64 bit, with Vulkan) there is the [YFAppstore](https://apps.yfserver.de), or `Labryothek-<version>.apk` from the same release:
left thumb walks, right thumb looks around, the rest are buttons on the screen. A controller works as well.

| Key | |
|---|---|
| W A S D, mouse | walk, look around |
| Shift / Ctrl | sprint / sneak |
| Q / E | lean round a corner |
| F | open doors, climb into wardrobes, hide under tables, take keys, light the torch, pull books, read notes |
| H | show the way to the next key or the goal |
| T | with two players: show the partner a place, or a ghost you look at |
| Esc | pause and settings |

Every key and controller button can be changed in the settings.

While the Discord app is running on the same PC, friends see "Playing Labryothek" there, with the difficulty (`Labryothek.Core/Discord.cs`). It makes no difference whether the game was installed or is a single EXE. The switch for it is in Discord: Settings > Activity Privacy; the game says under Settings > Game how it stands with Discord.

The first start asks for language, brightness, graphics and the volumes, then offers a short tutorial (later under **Tutorial** in the main menu).

## Credits

- Godot logo (`Pictures/godot.svg`): © Andrea Calabró, [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).
- Key in the lock: [Lock and big key](https://bigsoundbank.com/lock-and-big-key-s0378.html) by Joseph Sardin (BigSoundBank), CC0.
- Surfaces and scans (`Labryothek/Looks/`), all CC0 from [Poly Haven](https://polyhaven.com): dark_wood, stone_tiles_02, leather_red_03, velour_velvet, GothicCabinet_01, marble_bust_01, vintage_grandfather_clock_01; made smaller.
- Footsteps: three recordings from the first version of the game; their author is not known any more. If they are yours, please open an issue.

## Folders

- `Labryothek/`: the game (Godot project)
- `Labryothek.Core/`: the rules without any graphics: maze generator, halls, keys and doors, ghost, level builder
- `Labryothek.Test/`: unit tests of the core, and hand-made mazes for the checks
- `Leaderboard/`: the server for the list of the daily maze (Python, no packages); `python Leaderboard/server.py --selftest` checks it
- `Relay/`: joins two players over the internet (Python, no packages); `python Relay/server.py --selftest` checks it. It runs from `Relay/compose.yaml`, behind a tunnel at `labryothek.yfserver.de`.
  A web server in front of it (`nginx.conf`) hands out the mods from `Relay/mods` under `/mods/`
- `Mods/`: how to make a mod ([README](Mods/README.md)), our own (three examples and seven interfaces), and the tool that looks at mods and puts them on the list
- `Sculpting/`: writes the figures (player, torch, ghost) into `Labryothek/Figures/`: `node Sculpting/build.mjs`, then `blender --background --python Sculpting/refine.py`;
  furniture and plants: `blender --background --python Sculpting/furniture.py`; paintings: `Sculpting/paintings.py`; the book on the loading screen: `Sculpting/loading.py`; the pages of the book on the lectern: `Sculpting/folio.py` (see their first lines); to see how the player stands in the main menu without opening the game: `Sculpting/film.py`
- `tools/height_from_normal.py`: works out the height map of a photographed surface (Python with numpy and Pillow)
- `tools/calm_wood.py`: makes the quiet wood of walls, boards and handrails out of the photographed dark one (Python with numpy and Pillow)
- `tools/shaders.sh`: makes the shaders of the Android version ready on the PC, so its first start takes half as long; the release does it by itself, on your own PC run it before exporting, and again after a change of a shader, a material or the version of Godot
- `tools/`: writes the sounds into `Labryothek/Sounds/` (pure Python, no packages)

## How it works

- The library is real geometry, built in code (`MazeMesh.cs`): bookcases with depth and single books, panelling, stone slabs,
  a plank ceiling on beams, wardrobes with louvred doors. Wood and stone are noise textures, so there are no picture files for them.
- `Decor.cs`: flickering candles on shelves and in corners (they nearly go out beside the ghost), cobwebs (`cobweb.gdshader`) under the ceiling,
  across corridors and in shelves, and books that fall out of the shelves by themselves, more often when the ghost is near. The ghost does not hear them.
- `Intro.cs`: the logos when the game starts (Godot, YF Apps, Labryothek); the first maze is made behind the first one, which does not move, so no animation is held up. The logos as files: `Sculpting/labryothek-logo.svg`, `Sculpting/yf-apps-logo.svg`.
- `Torch.cs`: the torch burns for two minutes, weaker and more restless for the last 30 seconds, then it is really dark: candles, moonlight and a faint glow are all that is left. In the dark the ghost sees the player
  from 4 cells instead of 7 (sneaking 2.5 instead of 4.5). Lighters
  (one per 40 cells, they twinkle: `glint.gdshader`) lie in gaps between the books; F takes one and lights the torch with it, the used one turns up elsewhere. Can be switched off in the settings,
  where the gamma slider with its test picture is, too (applied in `lens.gdshader`).
- Keys (`Locks.cs`) lie in such gaps as well (`Plan.Nooks` in the ground plans, `MazeMesh.ChooseNooks` in cells) and twinkle in their colour; F takes them. Only where no bookcase is near one lies on the floor.
- Shelves that move (`Shifting.cs`, rules in `ShiftingShelves.cs` of the core): in generated mazes one bookcase per 60 cells is not a wall but a block in a corridor. Every 35 to 70 seconds one of them
  moves to another corridor near you while nobody looks, never during a hunt: one way closes, another one opens. Everything stays within reach and no way leads round a door. Can be switched off in the settings.
- Doors are carved leaves with iron straps; the glass in their middle has the colour and the shape of the key (`Locks.cs`).
- Fire (`fire.gdshaderinc`) is a cloud of heat that is looked through per pixel, so it has no edge: the torch, the torches on the walls and the fireplaces. The flame of the torch is dragged along and gets
  darker when one moves fast; its rags shrink and char as they burn down (`rags.gdshader`).
- Walls (`Walls.cs`): mostly bookcases, but also bare masonry with torches, ivy and cracks, tapestries, star charts, broken shelves, timber framing with old plaster, faded wallpaper, cabinets of curiosities,
  niches with the slab of a grave, and on the outermost walls
  tall windows with leaded panes or only iron bars, which the moon shines through (a real light with shadows, so their pattern lies on the floor; `moonbeam.gdshader` shows it in the hazy air, and from afar on the floor as well). The view outside (`outside.gdshaderinc`) is worked out per pixel from the way one looks: lake, mountains, a ruin and firs that shift when one walks past. Beside stairs there is panelling with a handrail.
- Couches with a side table stand on most raised places with a railing (`Couch.cs`), only to look at; paths and ghost go round them.
- Halls: generated mazes have 1, 3 or 6 larger rooms (by size), twice as high as the corridors: a reading room with a table, a stone chamber with an altar
  and a wrecked one with a heap of books. One piece stands in the middle and the rest stays free; only a hall 7 cells long has two. Every open area of at least 3 x 3 cells is a hall (`Halls.cs` in the core); in the level builder you choose what stands in it, or nothing.
- Towers (Play > Tower, `PlanTower.cs` in the core): 3 or 4 floors, each a ground plan of free shapes in a style of its own, joined by wide stairs (`PlanStairs.cs`). The golden book lies at the top. The floors lie beside each other,
  each one level higher, never one above the other: a tower is a flat plan whose places have a height (`Plan.FloorAt`); the stairs fill the gaps between the floors (`Flight`). The map darkens the other levels.
- Daily mazes (Play > Daily): the same three for everybody on the same day, each with a best time of its own.
- Map codes (`MapCode.cs` in the core): every generated maze has a code of eight letters (victory screen, or "Copy map code" in the pause menu). Play > By code makes the same maze again. A change to the generators that gives other mazes for the same seed
  must count up `MapCode.Version`; `MapCodeTests` notices it.
- The archivist's diary (`Diary.cs`): twelve pages, one lies in a bookcase of each generated maze until all are found. They come in their order and can be read again in the main menu.
- The blind ghost (Play > Ghost > Blind, `Ghost.Blind`): Tilda, the archivist's apprentice. She sees nothing, hears much farther and hunts noises; whoever sneaks or stands still is safe unless she runs into them. Best times against her are kept apart.
- Balthasar (Play > Ghost > Clockwork, `Ghost.Clockwork`, `BrassFigure.cs`): stands still while a player sees him in the light, and comes when nobody does. Every look costs his spring some seconds; when it has run down he sinks down and winds himself up again. A falling star makes him look up and begin his count anew.
  His parts and the instruments of the observatory: `blender --background --python Sculpting/stargazer.py` (`Figures/sternwarte.glb`); his sounds: `python tools/make_star_sounds.py Labryothek/Sounds`. Best times against him are kept apart.
- Towers of cells (`Tower.cs` in the core), only in the level builder and its checks by now: wound around an open reading hall. Every upper floor has a gallery with a railing above it, and no two floors of a tower are built alike:
  one has a room with a loft, one a raised room with stairs on both sides, one a large hall, one only winding corridors. The golden book lies in the highest raised place. The floors lie beside each other, each one level higher, never one above the other: a tower is a flat map whose cells have a height (`Cell.Level`, `Cell.FloorAt`). The map darkens the other levels.
  The stone chamber has an altar, a wheel of candles, chains and a cage.
  Paintings: four portraits whose eyes follow you are painted by `portrait.gdshader`, twelve more come from `Pictures/gemaelde.png`: scenes rendered in Blender and turned into brush strokes. None hangs twice before all of them were there.
  F hides under a table like in a wardrobe: you crawl there on hands and knees between two of its legs, the cloth gives way, and can look all the way round; you come out where you look; crouching behind furniture keeps you out of the ghost's sight.
- The hunting ghost is a little faster than a running player, so on a straight way it wins. Break its sight round two or three corners: it goes to where it lost you, looks around there and hears nothing meanwhile.
  It starts at least 24 cells of way from you (`Ghost.FairStart`), behind the first locked door if there is no such place before it, and at another random place each time it caught you.
- Hunting from afar the ghost comes on all fours, close by it gets up; its face follows you.
- The ghost (`GhostFigure.cs`) is a sculpted figure like the player: an ink-soaked archivist with four arms, the small pair covers its eyes
  until it sees you. It strides, listens, searches close to the floor, tears its hands away and screams, hunts, and grabs you. The picture
  follows the core's path softly, its legs go as far as it does.
- The player is a hooded keeper of the library with a mended porcelain mask and a great book on the back (`PlayerFigure.cs`). It stands in the main
  menu, breathes, shifts its weight and looks around, first with the head, then with the body (`PlayerIdle.cs`); looking down you see its body and legs, which walk, run, sneak and lean along; a foot stays where it came down until its next step (`PlayerLegs.cs`). Model and moves are sculpted in code:
  `node Sculpting/build.mjs` writes the player, the torch and the ghost into `Labryothek/Figures/` and a page to look at the figures,
  `Sculpting/Spielfigur.html`. Ghost: `ghost.mjs`, `ghostmoves.mjs`. `Sculpting/refine.py` (Blender) then gives them real feathers, hair strand by strand and folds in the cloth.
- Every room of a ground plan has a theme (`PlanRooms.cs` in the core): reading room, room with a fireplace, archive, winter garden, study, hall of statues. The furniture comes from
  `Figures/einrichtung.glb` (`Sculpting/furniture.py`, Blender) and wears the surfaces of the walls (`Furnishings.cs`). It never closes a way; the ghost looks over most pieces, unless the player crouches behind them.
- The mood (`Mood.cs`): cold mist creeps over the floor (`mist.gdshader`, off with the fog), dust hangs in the air and glitters in torch light and moonlight (`dust.gdshader`),
  a weak fire burns redder, halls echo and a wardrobe muffles everything. Close to the ghost it gets cold: the colours leave, and when it has seen you ink runs in from the edges and beats with your heart.
- The torch has weight: it swings with the steps, comes after when the view turns, and gives way to walls in good time.
- The picture looks filmed (`lens.gdshader`): cold shadows and amber lights, light that bleeds red, soft dark corners, grain and a smear while the view turns; standing still, the head
  still moves a little. Settings: Video > Film look and Motion blur, Game > Head movement.
  Its sounds are made by `python tools/make_ghost_sounds.py Labryothek/Sounds`.
- (G) or the settings switch the graphics between low, medium, high and ultra; the settings also change each part alone. The frame rate is shown on a small plate (`FrameRate.cs`), if switched on. Upscaling (`fsr`): off, FSR 1 (fast), FSR 2 (better, smooths the edges itself) or simple (the cheapest, used by low), with the render scale. Without fine details, as on low, the figures have about an eighth of their triangles (`Figure.cs`). Low is meant for phones and laptops without a graphics card of their own, and puts speed before looks.
- Weak PCs (`Speed.cs`): at the first start the game picks the preset itself, high for a graphics card of its own and low for one inside the processor, and corrects it by what the menu costs. On low, "Adaptive resolution" draws fewer
  pixels while the graphics card is too slow for 60 frames per second and more again later, and without "Fine details" the lens (`lens.gdshader`) leaves out everything that needs a blurred picture. Its colours then come from a table (`Film`),
  and it only looks at the picture itself, which costs a copy of it, while the view turns or the ghost is near (`ChooseLens`); fire and plaster are worked out more simply (`#ifdef LIGHT`), and the shadows of figures have 10,000 triangles. Whoever changes the colours in `lens.gdshader` changes them in `Film`, too. For all presets, shadows come from simpler
  shapes: walls without their round edges (`Carpenter.Place`), figures with an eighth of their triangles (`Figure.Rough`). A menu behind another window is drawn only 30 times per second. Without Vulkan and Direct3D 12 the engine falls back to OpenGL: playable, but plainer (no fog, fewer variations of the walls).
- What makes low fast (`ApplySpeed`, `ChooseSurfaces` in `Speed.cs`): half of the lines, no shadow from the torch, surfaces without relief, hollows and gloss, boards without round edges (`Carpenter.Sharp`, from the next maze on), a figure with 40,000 triangles. On phones the light is worked out for each corner instead of each pixel.
  Textures (`textures`) take a coarser step of the same picture. That shows, but saves little on an Intel UHD; it helps where the memory is slow. Signs that have to be read are left out. Whoever adds a shader that is lit adds it to `Dear`.
- Phones (`Mood.cs`, `ApplyAir`): their renderer has no volumetric fog, ambient occlusion or indirect light. One pass over the whole picture (`air.gdshader`) does the first two there, a light without shadows the third, all by the same settings.
  "Full resolution" (high and ultra) draws as many pixels as the glass has, up to 1200 lines for the maze; otherwise everything is drawn with 900 lines. To see it on a PC: `--rendering-method mobile` in front of the `--`.
- What the bookcases hide is not drawn (occlusion culling), and only books near the player throw shadows.
- Languages: English, German, Spanish, French, Portuguese (Brazil), Russian and simplified Chinese, chosen under Settings > Game; at first that of the system. The code is written in English,
  `languages.json` has every text in the other languages side by side (`Languages.cs`). `--language=de` starts a check run in another one.
- Main menu (`Menu.cs`: under Play a card per difficulty, or with Custom one per maze in `Documents/Labryothek`, where the level builder saves; ghost on/off, settings) in front of a live corridor; Esc pauses. A clock, a victory screen and best times per difficulty, with
  and without the ghost apart. Settings and best times are saved in `user://settings.cfg` (`Options.cs`).
- First start (`Welcome.cs`): four short pages, a candle is lit for each; the corridor beside them shows at once what a setting does. They come again until the last page was answered (`welcomed` in `settings.cfg`).
- Tutorial (`Lessons.cs`, its maze in `Tutorial.cs` of the core): one thing to do at a time, shown with the keys of the device in use; the next comes when it is done. The ghost there waits until the player hides or comes too close, looks for them once and leaves.
- The goal (`Goal.cs`): the golden book lies open above a pedestal, leafs through itself and lets letters rise, between candles
  and a magic circle; it bursts into light when found.
- Settings (`Settings.cs`, `Options.cs`): game, controls, controller, video, graphics and audio, each with "Back to defaults". Every key and
  controller button can be changed (`Controls.cs`); a key that is already taken swaps places. Controller: left stick walks, right stick looks,
  RT sprint, LT sneak, LB/RB lean, X doors and wardrobes, Y hint, D-pad up sign for the partner, Start menu; in menus A picks, B goes back, LB/RB change the page,
  the right stick scrolls. The menus do not use the engine's way through the buttons (`Steering.cs`): up and down go line by line to what is chosen there, left and right change sliders and lists, and a bright frame shows where one is. A press that comes right after a page has changed does not count.
  `--only=pad` plays through them with a controller.
- The music of the main menu is composed and calculated by `tools/make_music.py` (see its first lines), no recordings.
- All sounds but those of the ghost (menu, steps, doors, keys, the room, the golden book) are made by `python tools/make_room_sounds.py Labryothek/Sounds`; the steps are real recordings (`tools/footsteps`), made softer, and so is the key in the lock (`tools/lock`, from [Lock and big key](https://bigsoundbank.com/lock-and-big-key-s0378.html) by Joseph Sardin, CC0).
  They are meant to be eerie: a drone that rubs against itself, whispers and steps far away, a music box that runs down at the end.
- The nightmare (Play > Ghost > Nightmare, `Haunting.cs`): Ansgar and Tilda in the same maze, half as many lighters and no hint.
- Riddles (`Riddle.cs` in the core, `Riddles.cs`): from medium on many mazes hide a way behind a bookcase. A note says in which order three books with a sun, a moon and a star on their backs have to be pulled; a wrong one makes noise and all slide back.
- Places (`Realm.cs` in the core, `Realms.cs`): in the cellar water stands on the floor (`water.gdshader`) and every step is louder, in the attic some boards creak, over the observatory there is a sky (`dome.gdshader`) from which a star falls about once a minute and lights up the whole maze. A shader that includes `fire.gdshaderinc` belongs into the list `Noisy` (`Speed.cs`), or the game hangs while it starts. A place is part of the map code.
- A maze left in the middle (`KeptRun.cs` in the core, `Kept.cs`): written into `settings.cfg` at every pause, also when a phone puts the game into the background, and gone on with by "Continue" in the main menu. The maze is made anew from its code or drawing; doors, shelves, books, keys, torch, time and place come from there, the ghosts start far away. One maze only, after 15 seconds, and none for two players.
- On a phone the device itself vibrates (`Main.Buzz`), with the same strength option as the controller (Settings > Touch).
- The story (`Story.cs` in the core, `Pages.cs`): eight chapters, each a fixed maze with its own ghosts. In the sixth and the last one the golden book has to be carried back to the start.
- Achievements and statistics (`Deeds.cs` in the core, `Pages.cs`), in the main menu. They are kept in `settings.cfg`; mazes from the level builder on trial and the tutorial do not count.
- Together (`Together.cs`): one player opens the game, the other one types what it says there: over the internet the code of a room (`Online.cs`, WebSocket to the relay, which only passes messages on), in the same network the address (UDP port 24817). Both make the same maze from its code; the host leads the ghosts and the shelves, keys and doors count for both, each has a torch of their own. The partner is an orange dot on the map. Both need the same version (`Speaks`: count it up when the messages between the two change).
  A sign (`Signs.cs`) is seen by both through all walls and on the map for eight seconds. A chapter of the story: both read its page first, and the maze stands still until both have begun; in the sixth and the last one, whoever takes the golden book has to carry it out, and it goes back when they are caught. Everybody's own story goes on only if the chapter was their next one.
  `--only=host` and `--only=join` at the same time check it, both with `--room=<new file> --relay=ws://127.0.0.1:8197` and `RELAY_PORT=8197 python Relay/server.py`; with `--chapter=0` to `7` a chapter.
- Subtitles (`Captions.cs`, Settings > Game): every sound goes through `Sounds.Play` or `Sounds.Vary`, which tell its name and place; the arrow turns with the view. Larger texts scale everything on the screen (`Main.TextScale`).
- The list of the daily maze (`Scores.cs`, `Leaderboard/`) is switched off: `Menu.ScoreServer` is empty, so there is no button for it, nothing is asked or sent, and the own best times stay on the computer. With an address there, nothing is sent until the player types a name under Play > Daily > Today's best. The server keeps name, time and a hashed random number for 30 days. It would run with `docker compose up -d` in `Leaderboard/`, behind a tunnel for `labryothek.yfserver.de`.
- Level builder (`PlanEditor.cs`, `Draft.cs` in the core): rooms in seven shapes, corridors, start, golden book, keys and doors, drawn on a board; "Generate" makes a maze to go on with. Undo, redo, and it says what is still missing. The draft is kept as `user://plan-draft.json`, saved mazes lie in `Documents/Labryothek` and under **Play > Custom**.
- Mods (`Mod.cs` in the core, `Mods.cs`, `ModsPage.cs`): ZIPs in `user://mods`, and on a PC also ZIPs and folders in `Documents/Labryothek/Mods`. They are looked at before they are taken: only pictures, sounds, models, mazes and colours the game knows by name, and plain fonts, within limits, never code.
  `Sounds.Asset`, `Sounds.Picture` and `Photos` ask `Mods.Read` first, so sounds and looks change with a start; the mazes are unpacked to `user://mods/mazes`. The list is `index.json` at `labryothek.yfserver.de/mods`, asked for only when the page is opened.
  The interface takes its colours and shapes from `Interface/interface.json` (`Skin.cs`), and those a mod changes from the mod; `--only=face` takes pictures of all of it, with `--face=<id>` of a mod in `<folder>/maps/Mods`.
  While the game runs with mods there is a file `running`; if it is still there at the next start, the game fell, and all mods are off. In the checks `--mods=<address>` gives another list; `tools/check_mods.sh <godot> <folder>` installs the examples, plays with them and falls.
- The old level builder (`Editor.cs`), used only by the checks (it draws in cells), drawn on a 3D model of the maze (`EditorView.cs`: low walls, no ceiling, rooms with their furniture;
  only the chunks around a change are built anew): draw with the left button, right button = bring back what was there before, wheel = zoom, middle button = turn, WASD = move, F = whole maze, number keys pick
  the tool, C the colour, R turns a wardrobe or the first view at a start, Ctrl+Z/Ctrl+Y. Tables, altars, heaps of books and wardrobes (against the wall you choose) stand only where you put them.
  Generated mazes and files without `Furniture` in any cell are furnished by the game itself; the builder writes that down, so it can be changed. The maze is kept as a draft (`user://draft.json`). Saved mazes: **Play > Custom**.
  Floors: + and - (Page Up/Down) choose the floor that new cells lie on, 1 to 5. The stairs tool (T, R turns) takes three cells up to the next floor and opens both ends; right button or a change to one cell takes the whole flight away.
  Next to a lower floor a raised one gets its railing by itself, or a wall where nothing is to be looked down on. "Tower" generates one to build on. Like in the towers, floors lie beside each other, never one above the other.
  Maps keep it as `Level`, `Floor` and `Stairs` per cell; older files without them load as before.
- There is no 2D view, on purpose.
- Sounds, figures, pictures and the font are read as they are (`Sounds.Asset`), without Godot's import: a `.import` file with
  `importer="keep"` beside each of them says so. A new file needs one, too. Only the photos of the surfaces (`Looks/*.webp`, `Photos` in `Scans.cs`) are
  imported: packed for the graphics card they take a quarter of the memory and are there at once.

## Develop

- Start: `dotnet build`, then `<godot .NET exe> --path Labryothek`. After a clone, or when a photo in `Looks/` has changed, run `<godot .NET exe> --headless --path Labryothek --import` once (a minute).
  The game also starts without it and looks the same, but reads the photos raw: slower, and with errors in the log.
- Unit tests: `dotnet test`.
- Check of the game: add `-- --check=<folder>` (and `--seed=<number>`); it walks to the goal by itself, saves screenshots to the folder,
  (`--plan=any` or a style such as `--plan=snail`: in one of the new maps of free shapes instead of cells; with `--rooms=1` pictures of its rooms and furniture, with `--dark=1` without the torch),
  prints the frame rate and exits with 1 if it did not arrive. `--fps=60` limits the frame rate; `--ghost=0` to `4`: asleep, awake, blind, both, Balthasar; `--poses=1`: only the pictures; `--quality=0` to `3`: graphics; `--hidden=1`: off the screen, without the focus and without VSync (`tools/hidden.sh`); `--difficulty=0` to `2`: maze; `--tower=1`: a tower (with `--plan=any` one of free shapes);
  `--menu=1`: clicks through the menus instead (`--menu=2` without its long parts, which `--only=hero,torch,halls,wardrobe,lens,decor,notice,door,walls,tower,floors,stride,mood,figures,languages` run on their own, side by side); `--maps=1`: walks all hand-made mazes; `--editor=1`: builds, plays and saves a maze;
  `--icons=1`: takes the pictures of the tools (`Pictures/tool_*.png`) from the models anew; `--headless --check=folder --examples=Pictures`: draws the examples on the page to choose a maze (`Pictures/maze*.png`, `tower*.png`) anew, after a change of the generators;
  `--only=weak --plan=any`: what a frame costs in five places on each preset, or with `--sets=aa=1;shadows=0,fog=1` for changes to low (`--base=3`: to ultra; `--tall=1440`: another size of the picture); a weak PC on a strong one: `--rendering-driver d3d12 --gpu-index 1` before the `--` paints with the processor, `start /affinity 3` leaves two threads;
  `--only=phone --finger=58 --wide=1600 --tall=1000`: the menus as on a tablet, with `--finger=90 --wide=2000` as on a phone (`--finger`: how high a button has to be; `--wide`: how wide the window is);
  `--settings=1`: settings, other keys and controller, switches to fullscreen for a moment.
- Release: every push to `main` creates the next version for Windows and Android (`.github/workflows/ci.yml`). The version is the last tag + 1 patch;
  `[minor]` or `[major]` in the commit message or pull request title bumps more.
