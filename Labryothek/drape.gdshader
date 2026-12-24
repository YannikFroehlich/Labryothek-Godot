shader_type spatial;
render_mode cull_disabled, diffuse_burley;
// The cloth over a table: one layer of heavy velvet that is seen from both sides. A hand can lift it.

#include "fire.gdshaderinc"

instance uniform vec2 lifted = vec2(0.0); // round the table, and how much (0..1)
varying float down;                       // 0 = edge of the table, 1 = hem
varying float opened;
varying vec2 flat_at;

void vertex() {
	down = UV.y;
	flat_at = VERTEX.xz;
	float a = atan(VERTEX.z, VERTEX.x), off = abs(mod(a - lifted.x + PI, TAU) - PI);
	opened = lifted.y * smoothstep(0.95, 0.2, off);
	// It is gathered upwards and hangs in small folds then
	vec2 out_there = normalize(VERTEX.xz + vec2(1e-5));
	VERTEX.y += opened * down * 0.27;
	VERTEX.xz += out_there * opened * down * (0.035 + 0.028 * sin(a * 34.0));
}

void fragment() {
	vec2 p = vec2(UV.x * 48.0, down);
	float lies = step(down, 0.001);
	float weave = fire_noise(mix(vec3(UV.x * 900.0, down * 190.0, 0.0), vec3(flat_at * 330.0, 0.0), lies)), worn = fire_noise(mix(vec3(UV.x * 40.0, down * 5.0, 3.0), vec3(flat_at * 9.0, 3.0), lies));
	vec3 cloth = mix(vec3(0.115, 0.010, 0.016), vec3(0.19, 0.020, 0.024), worn) * (0.75 + 0.5 * weave);
	// A woven border of leaves between two lines
	vec2 leaf = vec2(fract(p.x) - 0.5, (down - 0.85) * 9.0);
	float line = smoothstep(0.010, 0.004, abs(down - 0.775)) + smoothstep(0.010, 0.004, abs(down - 0.925)) + smoothstep(0.012, 0.006, abs(down - 0.985));
	float side = sign(leaf.x), petal = length(vec2(abs(leaf.x) - 0.23 - leaf.y * 0.12, leaf.y * 0.62 + abs(leaf.x) * 0.5 - 0.1)) - 0.16;
	float stem = abs(leaf.x) - 0.035;
	float gold = clamp(line + (down > 0.79 && down < 0.91 ? smoothstep(0.03, -0.03, min(petal, stem)) : 0.0), 0.0, 1.0) * (0.55 + 0.45 * weave);
	ALBEDO = mix(cloth, vec3(0.33, 0.20, 0.055), gold);
	ROUGHNESS = mix(0.95, 0.5, gold);
	METALLIC = 0.4 * gold;
	RIM = 0.6 * (1.0 - gold);
	RIM_TINT = 0.8;
	BACKLIGHT = vec3(0.20, 0.022, 0.018) * (1.0 - 0.7 * gold); // a light on the other side shows through
}
