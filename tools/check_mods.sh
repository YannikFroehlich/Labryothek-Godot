#!/bin/sh
# Everything about mods, in three starts of the game with the same folder: installs the examples from a list, plays with them and updates one, falls. Then a look at each interface.
# Usage, from the root of the repository: tools/check_mods.sh <Godot> <empty folder for pictures> [more arguments for the game]
set -e
godot=$1 out=$2; shift 2
rm -rf "$out/mods" "$out/maps" "$out/site" "$out/newer"; mkdir -p "$out/site"
dotnet run --project Mods/Tool -- Mods/three-old-plans Mods/rainy-night Mods/moonlit-library --to "$out/site"
python -m http.server 8100 --bind 127.0.0.1 --directory "$out/site" 2>/dev/null & server=$!
trap 'kill $server' EXIT
start() { "$godot" --path Labryothek -- "$@" --check="$out" | sed -n "/^ONLY/,\$p"; }
start --only=mods --mods=http://127.0.0.1:8100 "$@"
cp -r Mods/rainy-night "$out/newer"
sed -i 's/"version": 1/"version": 2/' "$out/newer/mod.json"
dotnet run --project Mods/Tool -- "$out/newer" --to "$out/site"
start --only=modded --mods=http://127.0.0.1:8100 "$@"
test ! -e "$out/mods/running" || { echo "the game ended, but the file that watches it is still there"; exit 1; }
touch "$out/mods/running"
start --only=fallen "$@"
for face in Mods/*/Interface; do
    mod=$(dirname "$face") id=$(basename "$(dirname "$face")")
    mkdir -p "$out/$id/maps/Mods"
    cp -r "$mod" "$out/$id/maps/Mods/"
    start --check="$out/$id" --only=face --face="$id" "$@"
done
