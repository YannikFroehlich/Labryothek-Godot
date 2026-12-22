shader_type spatial;
render_mode cull_disabled;
// The pages of the golden book: glowing lines of writing. A "turning" sheet leafs over by itself, again and again.
#include "res://rune.gdshaderinc"

uniform bool turning = false;
uniform float width = 0.15;
uniform float power = 1.0;
instance uniform float phase = 0.0;

void vertex() {
	if (turning) {
		float t = fract(TIME * 0.17 + phase);
		float turn = PI * smoothstep(0.05, 0.5, t);
		float a = turn - 0.8 * sin(turn) * UV.x; // the outer edge lags behind
		VERTEX.xy = width * UV.x * vec2(cos(a), sin(a)) + vec2(0.0, VERTEX.y);
		NORMAL = vec3(-sin(a), cos(a), 0.0);
	}
}

void fragment() {
	vec2 at = vec2(UV.x * 11.0, UV.y * 13.0);
	vec2 cell = floor(at);
	bool margin = UV.x < 0.1 || UV.x > 0.9 || UV.y < 0.08 || UV.y > 0.92;
	float word = step(0.18, rune_random(cell.x + cell.y * 17.0));
	float ink = margin ? 0.0 : word * rune(vec2(fract(at.x), 1.0 - fract(at.y)), cell.x + cell.y * 13.0);
	ink *= clamp(1.6 - 2.5 * fwidth(at.y), 0.0, 1.0); // too small to read: fade
	ALBEDO = mix(vec3(0.5, 0.31, 0.1), vec3(0.2, 0.06, 0.01), ink);
	ROUGHNESS = 0.9;
	EMISSION = (vec3(1.0, 0.36, 0.03) * ink * 1.3 + vec3(0.45, 0.19, 0.025) * (0.22 + 0.5 * (1.0 - UV.x) * (1.0 - UV.x))) * power;
}
