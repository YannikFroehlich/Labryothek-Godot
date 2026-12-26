#!/bin/sh
# Runs a check that needs the graphics card without showing its window: tools/hidden.sh <godot .NET exe> --check=<folder> --plan=any --rooms=1 ...
# The window would show up for a moment and take the focus before the game can move it: only the engine's own settings are early enough.
cd "$(dirname "$0")/../Labryothek" || exit 1
[ -e override.cfg ] && { echo "Labryothek/override.cfg is there already"; exit 1; }
trap 'rm -f override.cfg' EXIT INT TERM
printf '[display]\nwindow/size/mode=1\nwindow/size/no_focus=true\n[audio]\ndriver/driver="Dummy"\n' > override.cfg
godot=$1
shift
"$godot" --path . -- --hidden=1 "$@"
