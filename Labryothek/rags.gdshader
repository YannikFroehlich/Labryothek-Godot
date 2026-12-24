shader_type spatial;
render_mode diffuse_burley;
// The rags of the torch, soaked in pitch. From the top downwards they turn to coal, shrink in their cage and crumble;
// how much is left shows how long the torch will burn.

#include "fire.gdshaderinc"

uniform float left = 1.0;
uniform float heat = 1.0;   // of the fire on them
uniform float embers = 0.0; // glow on when it is out
varying vec3 at;

const float FOOT = 0.397, HEAD = 0.156; // where they begin on the stick, and how long they are

void vertex() {
	at = VERTEX;
	if (VERTEX.y > 0.35) { // below that it is the cord round the grip
	float high = clamp((VERTEX.y - FOOT) / HEAD, 0.0, 1.0), gone = 1.0 - left;
	float eaten = smoothstep(left - 0.35, left + 0.15, high) * gone;
	float crumbs = fire_noise(vec3(VERTEX.x * 120.0, VERTEX.y * 60.0, VERTEX.z * 120.0)) - 0.5;
	VERTEX.xz *= 1.0 - 0.5 * eaten - 0.12 * gone + 0.35 * crumbs * eaten;
	VERTEX.y = FOOT + (VERTEX.y - FOOT) * (1.0 - 0.5 * gone * high) + 0.012 * crumbs * eaten;
	}
}

void fragment() {
	ALBEDO = COLOR.rgb * 1.2;
	ROUGHNESS = 0.95;
	if (at.y > 0.35) {
	float high = (at.y - FOOT) / HEAD, grain = fire_noise(at * vec3(170.0, 90.0, 170.0)), rough = fire_noise(at * 55.0);
	// The rim of the coal, ragged
	float coal = smoothstep(-0.1, 0.1, high - (left * 1.15 - 0.28) + (rough - 0.5) * 0.5);
	vec3 cloth = mix(vec3(0.17, 0.10, 0.045), vec3(0.42, 0.29, 0.15), grain) * mix(0.75, 1.0, rough);
	ALBEDO = mix(cloth, mix(vec3(0.008), vec3(0.09, 0.085, 0.08), smoothstep(0.55, 0.9, grain) * (1.0 - left)), coal);
	ROUGHNESS = mix(0.8, 1.0, coal);
	// Cracks that glow, and a glowing seam where it eats on
	float crack = pow(1.0 - abs(2.0 * fire_noise(at * vec3(75.0, 60.0, 75.0) + vec3(0.0, TIME * 0.05, 0.0)) - 1.0), 5.0);
	float seam = coal * (1.0 - coal) * 4.0;
	float breath = 0.75 + 0.25 * sin(TIME * 2.1 + rough * 9.0);
	EMISSION = ALBEDO * vec3(1.0, 0.5, 0.2) * heat * mix(0.12, 0.5, clamp(high, 0.0, 1.0)); // in the light of its own fire
	EMISSION += vec3(1.0, 0.2, 0.025) * (crack * coal + 0.55 * seam) * breath * max(heat * 1.8, embers * 1.3);
	}
}
