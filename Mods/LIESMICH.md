# Mods für Labryothek

[English](README.md)

Ein Mod ist eine ZIP-Datei mit Labyrinthen, Klängen, Bildern, Modellen oder einer neuen Oberfläche für [Labryothek](../README.md). Spieler installieren ihn im Spiel unter **Mods**, am PC und am Handy.
In einem Mod steckt kein Programmcode: Du musst nicht programmieren können, um einen zu bauen, und niemand muss Angst haben, ihn zu installieren.

| Art | Was du ändern kannst | Was du brauchst |
|---|---|---|
| Labyrinthe | eigene Labyrinthe unter Spielen > Eigene | den Level-Editor im Spiel |
| Oberfläche | die Farben, Knöpfe, Seiten, Karte, Schrift und den Mauszeiger | einen Texteditor; für Knöpfe und Mauszeiger ein Bildprogramm |
| Klang | den Raum, Musik, Schritte, Türen, den Geist | ein Programm für Klänge, zum Beispiel Audacity |
| Aussehen | Holz, Stein, Leder, Stoff, Gemälde, den Geist, die Spielfigur, die Fackel, die Möbel | ein Bildprogramm, zum Beispiel Krita oder GIMP; für Modelle Blender |

Ein Mod kann auch alles zusammen enthalten.

## Dein erster Mod

Dafür brauchst du einen PC. Was du dort baust, läuft auch auf Handys.

1. Wähle im Spiel **Mods > Ordner öffnen**. Das ist `Dokumente/Labryothek/Mods`.
2. Nimm einen unserer Mods als Vorlage und entpacke ihn dort in einen eigenen Ordner:
   [Three Old Plans](https://labryothek.yfserver.de/mods/three-old-plans-1.zip) (Labyrinthe),
   [Rainy Night](https://labryothek.yfserver.de/mods/rainy-night-1.zip) (Klang),
   [Moonlit Library](https://labryothek.yfserver.de/mods/moonlit-library-1.zip) (Aussehen) oder, für eine Oberfläche, einen der Ordner [hier](.), zum Beispiel [Blueprint](blueprint).
3. Öffne `mod.json` mit einem Texteditor und gib dem Mod eine eigene `id`, einen `name` und einen `author`.
4. Lege deine Dateien an die Stelle der Dateien aus der Vorlage.
5. Zurück ins Spiel: **Mods > Installiert** zeigt deinen Mod, und was daran nicht stimmt, falls das Spiel ihn nicht benutzen kann.
   Labyrinthe sind sofort da, alles andere nach **Neu starten**.

## Was darin liegt

```
my-first-mod/
  mod.json                      wie er heißt
  preview.jpg                   sein Bild in der Liste, oder preview.png: 16:9, am besten 640 x 360
  Mazes/Alte Mühle.json         ein Labyrinth; so wie die Datei heißt es auch im Spiel
  Sounds/door_open.wav          die übrigen Dateien ersetzen die gleichnamigen des Spiels
  Looks/dark_wood_color.png
  Pictures/gemaelde.jpg
  Figures/geist.glb
  Interface/interface.json      die Farben der Oberfläche, siehe unten
  README.txt                    wenn du magst: Hinweise, und woher etwas stammt
```

Es müssen nur die Dateien da sein, die du ändern willst. Womit das Spiel nichts anfangen kann, steht unter **Mods > Installiert**. So fällt ein falscher Name auf.

`mod.json`:

```json
{
  "format": 1,
  "id": "my-first-mod",
  "name": "My First Mod",
  "version": 1,
  "author": "Dein Name",
  "text": {
    "en": "One or two sentences about it.",
    "de": "Ein oder zwei Sätze dazu."
  }
}
```

- `format`: 1, oder 2, wenn ein `Interface/` darin liegt. Das kennt das Spiel erst ab Version 1.10.
- `id`: 5 bis 40 Kleinbuchstaben, Ziffern oder Bindestriche. Sie bleibt für immer gleich, daran erkennt das Spiel deinen Mod.
- `name`, `author`: bis zu 40 Zeichen. Als `author` geht jeder Name, es muss nicht dein echter sein.
- `version`: eine ganze Zahl. Erhöhe sie bei jeder Änderung, die du veröffentlichst: Daran erkennt das Spiel Updates.
- `text`: je Sprache bis zu 300 Zeichen: `en`, `de`, `es`, `fr`, `pt`, `ru`, `zh`. Wessen Sprache fehlt, sieht den englischen Text.

## Labyrinthe

Baue ein Labyrinth im **Level-Editor** und speichere es: Die Datei liegt dann in `Dokumente/Labryothek`. Kopiere sie nach `Mazes/`. Es braucht einen Start, ein goldenes Buch, das man erreichen kann, und zu jeder Tür einen Schlüssel; der Level-Editor sagt, was fehlt.
Diese Labyrinthe spielt man allein. **Zu zweit** kennt nur Labyrinthe, die das Spiel selbst erzeugt.

## Oberfläche

In `Interface/interface.json` stehen die Farben und Formen von allem, was auf den Bildschirm geschrieben wird. [Die Datei des Spiels](../Labryothek/Interface/interface.json) nennt sie alle und sagt, wofür sie sind. In deiner muss nur stehen, was du änderst:

```json
{
  "text": "#eaf2ff",
  "button": "#0d3470e6",
  "corners": 0,
  "letters": "Bahnschrift, sans-serif-condensed"
}
```

- Farben sind `#rrggbb`, mit zwei weiteren Stellen, wenn etwas durchscheinen soll.
- `shade` verdunkelt hinter den Menüs die Bibliothek, damit man `text` lesen kann. Ist er hell, muss der Text dunkel sein; so macht es [Case File](case-file).
- `letters` sind Schriften vom Computer des Spielers. Genommen wird die erste, die er hat, und wenn er keine davon hat, die Schrift des Spiels. Android kennt `sans-serif`, `sans-serif-condensed`, `serif`, `monospace`, `serif-monospace` und `cursive`.
- `corners`, `edge` und `slant` formen die Knöpfe, `paper_ornaments` und `paper_grid` die Seiten, `saturation` nimmt dem Labyrinth die Farbe, und `pixels` macht die Seiten, die Karte und die Krallen des Geists grob.

Außerdem kann in `Interface/` liegen:

| Datei | Was sie ist |
|---|---|
| `letters.ttf` | eine eigene Schrift: einfaches TrueType, weder variabel noch farbig. Wofür sie keine Zeichen hat, zum Beispiel für Russisch und Chinesisch, das kommt aus anderen Schriften |
| `button.png`, `button_hover.png`, `button_pressed.png` | Bilder der Knöpfe, von 8 x 8 bis 512 x 512: normal, unter dem Mauszeiger, und gedrückt oder eingeschaltet. `slice` Pixel an jeder Seite behalten ihre Größe, die Mitte wiederholt sich. Sie liegen auch hinter größeren Dingen wie den Karten der Labyrinthe; die gewählte Karte bekommt `button_hover` |
| `pointer.png` | der Mauszeiger, quadratisch, von 16 x 16 bis 128 x 128. `pointer_x` und `pointer_y` sagen, wo seine Spitze ist |

Die Karten der Labyrinthe (`Pictures/maze0.png` und so weiter) behalten die Farben des Spiels, bis du eigene mitbringst. An ist immer nur ein Mod mit Oberfläche: Schaltest du einen ein, geht der andere aus.
Sieh dir jede Seite einmal an, auch in einer Sprache mit langen Wörtern wie Deutsch, und wenn du kannst, auf einem Handy.

## Klang

Die Originale liegen in [Labryothek/Sounds](../Labryothek/Sounds). Hör sie dir zuerst an und mach deine etwa genauso laut. Viele davon spielt das Spiel jedes Mal ein wenig höher oder tiefer ab.

| Datei | Wann man sie hört |
|---|---|
| `room.wav` | immer: die Bibliothek bei Nacht. Läuft als Schleife, das Ende muss also zum Anfang passen |
| `menu_music.ogg` | im Hauptmenü (als einzige Datei Ogg Vorbis, alle anderen sind WAV) |
| `step_walk1` bis `5`, `step_sneak1` bis `5`, `step_run1` bis `5` | deine Schritte: gehen, schleichen, rennen |
| `ghost_step1` bis `3`, `ghost_crack1` bis `4`, `ghost_scream`, `ghost_jumpscare` | der Geist: geht, bewegt seine Gelenke, hat dich gesehen, hat dich |
| `ghost_breath`, `ghost_whisper` | der Geist ist in der Nähe. Beide laufen als Schleife |
| `heartbeat` | dein Herz, wenn der Geist nah ist. Schleife |
| `door_open`, `door_locked`, `door_unlock`, `wardrobe_open`, `wardrobe_close` | Türen und Schränke |
| `shelf_move`, `book_slide`, `book_fall1` bis `3`, `bump` | ein Regal bewegt sich, Bücher, du rennst gegen etwas |
| `torch_light`, `torch_out`, `key_found` | die Fackel, ein Schlüssel |
| `goal_hum` (Schleife), `goal_found`, `victory` | das goldene Buch |
| `creak1` bis `3`, `splash1` bis `3`, `drip1` bis `3` | Dielen auf dem Dachboden, Wasser im Keller |
| `menu_hover`, `menu_click`, `logo_writing`, `logo_thread` | das Menü und die Logos am Anfang |

## Aussehen

**Oberflächen** ([Labryothek/Looks](../Labryothek/Looks)) sind quadratisch und wiederholen sich, ihre Ränder müssen also zueinander passen. Zu jeder gibt es das Bild `_color`, das Relief `_normal` (OpenGL) und `_surface`: der Schatten in den Vertiefungen in Rot, die Rauheit in Grün. Wenn du nur die Farbe änderst, reicht `_color`.

| Datei | Wo man sie sieht |
|---|---|
| `dark_wood` | Bücherregale, Balken, Holzböden, Türen |
| `calm_wood_color` | Vertäfelung, Bretter, Handläufe. Das Bild ist grau, die Farbe des Holzes gibt das Spiel dazu |
| `stone_tiles_02` | Wände und Böden aus Stein; mit `_height` für ihre Tiefe |
| `leather_red_03`, `velour_velvet` | Sessel; Sofas und Tischdecken (ebenfalls grau) |
| `GothicCabinet_01.glb`, `marble_bust_01.glb`, `vintage_grandfather_clock_01.glb` | Schrank, Büste und Standuhr |

**Bilder** ([Labryothek/Pictures](../Labryothek/Pictures)) behalten das Seitenverhältnis des Originals:

| Datei | Was sie zeigt |
|---|---|
| `gemaelde` | die Gemälde an den Wänden: ein Bogen mit vier mal drei Stück |
| `folio` | die Seiten des Buchs auf dem Lesepult |
| `laden_kerze1`, `laden_kerze2`, `laden_mond`, `laden_tinte` | der Ladebildschirm: von der Kerze beleuchtet in zwei Augenblicken, vom Mond beleuchtet, und was die Tinte schreibt |
| `key_gold`, `key_blue`, `key_purple` | deine Schlüssel am Bildrand |
| `maze0` bis `2`, `tower0` bis `2`, `tool_...` | die Karten unter Spielen, die Werkzeuge des Level-Editors |

Ein Bild darf PNG, JPEG oder WebP sein, egal was das Original ist.

**Modelle** ([Labryothek/Figures](../Labryothek/Figures)): `geist.glb` (der Geist), `spielfigur.glb` (die Spielfigur), `fackel.glb` (die Fackel), `einrichtung.glb` (alle Möbel).
Öffne in Blender das Original mit Datei > Importieren > glTF 2.0, ändere es, und speichere es mit Datei > Exportieren > glTF 2.0 mit den Einstellungen, wie sie sind. Formen und Farben kannst du frei ändern. Die Namen der Objekte, Knochen und Bewegungen müssen bleiben, bei Möbeln, Schrank, Büste und Uhr auch die der Materialien: Danach sucht das Spiel.

## Grenzen

Damit das Spiel auch auf Handys läuft.

| | |
|---|---|
| ZIP | bis 100 MB und 300 Dateien |
| Bilder | bis 2048 x 2048; Handys zeigen Oberflächen mit 1024 x 1024, meistens reicht das also |
| Vorschaubild | bis 1 MB |
| Schriften | bis 16 MB |
| Klänge | bis 3 Minuten und 24 MB; WAV als PCM mit 16 Bit, ein oder zwei Kanäle, bis 96000 Hz |
| Modelle | bis 40 MB, mit bis zu 24 Bildern darin |

## Was du benutzen darfst

- Was du selbst gemacht hast.
- Was andere für alle freigegeben haben, zum Beispiel mit CC0. Verlangt eine Lizenz einen Namen, wie CC BY, dann schreib ihn in die `README.txt` in der ZIP. Bei Schriften achte auf die SIL Open Font License und lege ihren Text als `LICENSE.txt` in die ZIP.
- Die Klänge, Oberflächen, Bilder und Modelle von Labryothek: Du darfst sie ändern und in kostenlosen Mods für Labryothek weitergeben. Für alles andere frag bitte vorher. Ausgenommen sind die Schritte (`step_...`): Das sind Aufnahmen, deren Urheber nicht mehr bekannt ist. Mach eigene oder lass sie weg.

Musik aus dem Radio, Figuren aus Filmen und Dateien aus anderen Spielen gehören dir nicht, auch wenn du sie verändert hast.

## In die Liste

1. Teste den Mod in deinem eigenen Spiel. Unter **Mods > Installiert** darf nichts rot sein.
2. Packe den Ordner als ZIP.
3. [Reiche ihn ein](https://github.com/YannikFroehlich/Labryothek-Godot/issues/new?template=mod.yml): auf GitHub, die ZIP hängst du dort an.

Jeder Mod wird angesehen, bevor er in die Liste kommt. Er muss funktionieren, du musst ihn weitergeben dürfen, und er muss für alle geeignet sein, die das Spiel spielen: kein Hass, nichts Sexuelles, keine Werbung, nichts über echte Menschen.
Für ein Update erhöhst du `version` und reichst ihn mit demselben Konto noch einmal ein. Soll dein Mod wieder aus der Liste, oder gehört einer der anderen eigentlich dir, dann schreib das in ein [Issue](https://github.com/YannikFroehlich/Labryothek-Godot/issues), und er wird herausgenommen. Wer ihn schon hat, behält ihn.

## Was nicht geht

Programmcode, andere Regeln und Kapitel der Geschichte können nicht in einem Mod sein.
