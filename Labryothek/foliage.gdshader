shader_type spatial;
render_mode cull_disabled;
// Leaves of the plants in pots: no two spots of the same green, some sick, light comes through them.

#include "fire.gdshaderinc"

uniform float dry = 0.0; // 1 = withered
varying vec3 at;

void vertex() {
	at = VERTEX;
}

void fragment() {
	float patch_ = fire_noise(at * 9.0), spot = fire_noise(at * 60.0 + 3.0), fibre = fire_noise(at * vec3(420.0, 60.0, 420.0));
	fibre = mix(fibre, 0.5, clamp(length(fwidth(at)) * 300.0, 0.0, 1.0)); // far away it would only flicker
	vec3 green = mix(vec3(0.022, 0.07, 0.016), vec3(0.06, 0.135, 0.03), patch_ * 0.65 + spot * 0.35) * COLOR.rgb;
	float sick = smoothstep(0.66, 0.86, spot * 0.6 + patch_ * 0.4);
	green = mix(green, vec3(0.13, 0.095, 0.025), sick * 0.8);
	vec3 brown = mix(vec3(0.05, 0.026, 0.011), vec3(0.17, 0.095, 0.04), spot) * COLOR.g;
	ALBEDO = mix(green, brown, dry) * (0.7 + 0.6 * fibre);
	ROUGHNESS = mix(0.42 + 0.3 * spot, 0.9, max(dry, sick));
	SPECULAR = 0.4;
	BACKLIGHT = mix(vec3(0.05, 0.085, 0.015), vec3(0.05, 0.025, 0.01), dry) * (0.5 + patch_);
}
