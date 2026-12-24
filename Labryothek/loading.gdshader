shader_type canvas_item;
// While a maze is made: a small fire in the dark, and a thread of gold that grows below it.

#include "fire.gdshaderinc"

uniform vec2 size = vec2(1600.0, 900.0);
uniform float done = 0.0;
uniform float age = 0.0;
uniform float gone = 0.0; // 1 = one sees through it

void fragment() {
	vec2 p = (UV - 0.5) * size / size.y; // the height of the screen is 1
	vec3 trail[5];
	for (int i = 0; i < 5; i++) {
		trail[i] = vec3(0.05 * sin(age * 1.3 - float(i) * 0.5) * float(i) / 4.0, 0.0, 0.0);
	}
	const float tall = 0.3;
	vec2 on = vec2(p.x, 0.06 - p.y) / tall; // stands a little below the middle
	float flicker = 0.88 + 0.12 * fire_noise(vec3(age * 5.0, 3.0, 1.0));
	vec3 color = vec3(0.012, 0.010, 0.012) + vec3(0.17, 0.065, 0.018) * flicker * exp(-dot(p - vec2(0.0, -0.05), p - vec2(0.0, -0.05)) * 9.0);
	vec4 fire = fire_seen(vec3(on, 2.0), vec3(0.0, 0.0, -1.0), 9.0, age, 2.0, trail);
	color = color * (1.0 - fire.a) + fire.rgb;
	// The candle it burns on
	vec2 wax = vec2(abs(p.x), p.y - 0.062);
	float candle = smoothstep(0.0015, -0.0015, max(wax.x - 0.021 - 0.004 * fire_noise(vec3(p.x * 160.0, p.y * 30.0, 0.0)), max(-wax.y, wax.y - 0.12)));
	color = mix(color, vec3(0.85, 0.62, 0.36) * flicker * (0.16 + 0.9 * exp(-max(wax.y, 0.0) * 26.0)) * (1.0 - 0.6 * smoothstep(0.004, 0.025, wax.x)), candle);
	color = mix(color, vec3(0.05, 0.03, 0.02), smoothstep(0.003, 0.0015, abs(p.x)) * step(0.045, p.y) * step(p.y, 0.063));
	float line = smoothstep(0.0022, 0.0006, abs(p.y - 0.285)), along = p.x / 0.22;
	color += line * step(abs(along), 1.0) * mix(vec3(0.09, 0.06, 0.03), vec3(1.0, 0.66, 0.26), smoothstep(0.02, -0.02, along * 0.5 + 0.5 - done));
	COLOR = vec4(pow(color / (1.0 + 0.35 * color), vec3(0.6)), 1.0 - gone);
}
