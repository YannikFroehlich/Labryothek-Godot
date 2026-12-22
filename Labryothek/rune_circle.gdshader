shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, shadows_disabled;
// The magic circle on the floor: two rings of letters that turn against each other.
#include "res://rune.gdshaderinc"

uniform float power = 1.0;
uniform vec3 glow = vec3(1.0, 0.34, 0.03);

float ring(float r, float at, float width) {
	return 1.0 - smoothstep(width, width + 0.006 + fwidth(r), abs(r - at));
}

float letters(vec2 p, float r, float inner, float outer, float count, float turn) {
	float a = fract(atan(p.y, p.x) / TAU + turn) * count;
	vec2 cell = vec2(fract(a), (r - inner) / (outer - inner));
	return cell.y < 0.0 || cell.y > 1.0 ? 0.0 : rune(vec2((cell.x - 0.5) * 1.3 + 0.5, cell.y), floor(a) + count);
}

void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	float r = length(p);
	float shape = ring(r, 0.97, 0.008) + ring(r, 0.8, 0.005) + ring(r, 0.62, 0.005)
		+ letters(p, r, 0.82, 0.95, 24.0, TIME * 0.015) + 0.8 * letters(p, r, 0.64, 0.78, 18.0, -TIME * 0.022);
	float breath = 0.75 + 0.25 * sin(TIME * 1.7);
	ALBEDO = glow * 0.7 * power * breath;
	ALPHA = clamp(shape, 0.0, 1.0) * 0.8 + 0.05 * (1.0 - smoothstep(0.3, 1.0, r));
}
