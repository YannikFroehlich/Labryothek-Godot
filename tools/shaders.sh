#!/bin/sh
# Makes the shaders for Android ready on this PC, so the first start on a phone or tablet takes only half as long: tools/shaders.sh <godot .NET exe>
# The Android export packs them (Labryothek/addons/shaders); they are not in the repository. Needs Vulkan, a graphics card or lavapipe.
cd "$(dirname "$0")/../Labryothek" || exit 1
[ -e override.cfg ] && { echo "Labryothek/override.cfg is there already"; exit 1; }
data="${APPDATA:-${XDG_DATA_HOME:-$HOME/.local/share}}/labryothek-shaders" # nothing else is in there
trap 'rm -rf override.cfg "$data"' EXIT INT TERM
rm -rf "$data" addons/shaders/ready
# What the shaders depend on is set as Godot sets it on a phone
printf '%s\n' '[application]' 'config/use_custom_user_dir=true' 'config/custom_user_dir_name="labryothek-shaders"' \
    '[display]' 'window/size/mode=1' 'window/size/no_focus=true' '[audio]' 'driver/driver="Dummy"' \
    '[rendering]' 'reflections/sky_reflections/texture_array_reflections=false' 'shading/overrides/force_lambert_over_burley=true' > override.cfg
# It has to play to the end; its checks may fail, on a slow processor they see too few pictures
"$1" --path . --rendering-method mobile --rendering-driver vulkan -- --hidden=1 --quality=0 --tall=225 --check="$data" --only=story 2>&1 | tee /dev/stderr | grep "^chapter 6" > /dev/null || exit 1
mv "$data/shader_cache" addons/shaders/ready && touch addons/shaders/ready/.gdignore
echo "$(find addons/shaders/ready -name '*.vulkan.cache' | wc -l) shaders are ready"
