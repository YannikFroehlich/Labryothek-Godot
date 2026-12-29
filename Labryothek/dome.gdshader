shader_type spatial;
render_mode unshaded, shadows_disabled, fog_disabled;
// The roof of the observatory: old glass, and above it more stars than anybody can count. Now and then one of them falls.

#include "fire.gdshaderinc"
#include "stars.gdshaderinc"

uniform float fall = -1.0; // how far the falling star is: 0 to 1
uniform float course = 0.0; // which way it goes
uniform float shine = 0.0;
varying vec3 at;

void vertex() {
	at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

vec3 stars(vec2 p, float many, float rare) {
	vec2 grid = p * many, cell = floor(grid);
	float own = star_hash(cell), pixel = fwidth(p.x) * many + fwidth(p.y) * many;
	float bright = pow(own, rare), size = max(0.05 + 0.09 * bright, 0.75 * pixel);
	float light = smoothstep(size, 0.0, length(grid - star_at(cell))) * bright * (0.8 + 0.2 * sin(TIME * (1.0 + 4.0 * star_hash(cell + 1.0)) + own * 90.0));
	return light * mix(vec3(0.62, 0.78, 1.0), vec3(1.0, 0.8, 0.58), star_hash(cell + 2.0));
}

void fragment() {
	vec3 way = normalize((INV_VIEW_MATRIX * vec4(-VIEW, 0.0)).xyz);
	// Every pane sits a little crooked, and old glass has waves
	vec2 pane = floor(at.xz * vec2(1.0, 2.0) + 0.001);
	way.xz += (vec2(star_hash(pane), star_hash(pane + 7.0)) - 0.5) * 0.02 + (vec2(fire_noise(vec3(at.xz * 7.0, 1.0)), fire_noise(vec3(at.xz * 7.0, 5.0))) - 0.5) * 0.012;
	float up = max(way.y, 0.02), turn = TIME * 0.0015;
	vec2 p = mat2(vec2(cos(turn), sin(turn)), vec2(-sin(turn), cos(turn))) * (way.xz / (1.0 + up));

	vec3 color = mix(vec3(0.035, 0.05, 0.1), vec3(0.008, 0.013, 0.038), smoothstep(0.0, 0.8, up));
	// The Milky Way: a band of dust and light
	float across = dot(p, normalize(vec2(0.62, 0.78))) - 0.08, band = exp(-across * across * 14.0);
	float dust = fire_noise(vec3(p * 5.0, 2.0)) * 0.6 + fire_noise(vec3(p * 13.0, 3.0)) * 0.28 + fire_noise(vec3(p * 31.0, 4.0)) * 0.12;
	float lane = smoothstep(0.42, 0.62, fire_noise(vec3(p * 6.0 + 9.0, 7.0)) + 0.25 * exp(-across * across * 220.0));
	color += band * smoothstep(0.25, 0.8, dust) * mix(vec3(0.12, 0.15, 0.27), vec3(0.26, 0.19, 0.2), exp(-across * across * 60.0)) * (1.0 - 0.75 * lane);
	color += stars(p, 26.0, 7.0) * 1.7 + stars(p + 3.7, 60.0, 4.0) * (0.35 + 0.9 * band) + stars(p + 8.1, 120.0, 3.0) * band * 0.5;

	// The falling star, with its tail behind it
	vec2 along = vec2(cos(course), sin(course)), head = along * mix(-0.75, 0.75, fall) + vec2(-along.y, along.x) * 0.12;
	float gone = clamp(dot(head - p, along) / 0.5, 0.0, 1.0), off = to_line(p, head, head - along * 0.5);
	float falls = step(0.0, fall) * smoothstep(1.0, 0.75, fall) * smoothstep(0.0, 0.08, fall);
	color += falls * vec3(0.75, 0.88, 1.0) * (3.5 * smoothstep(0.012 * (1.0 - gone) + 0.001, 0.0, off) * (1.0 - gone) + 0.35 * exp(-off * 16.0) * (1.0 - gone));
	color += vec3(0.1, 0.14, 0.22) * shine;

	// The glass itself: dirty towards its frame, and nearly blind when one looks along it
	vec2 edge = min(fract(at.xz * vec2(1.0, 2.0)), 1.0 - fract(at.xz * vec2(1.0, 2.0))) * vec2(1.0, 0.5);
	float dirt = fire_noise(vec3(at.xz * 3.0, 8.0)) * 0.7 + fire_noise(vec3(at.xz * 17.0, 8.0)) * 0.3;
	color *= (0.72 + 0.28 * smoothstep(0.0, 0.12, min(edge.x, edge.y))) * (0.72 + 0.4 * dirt);
	ALBEDO = mix(color, vec3(0.013, 0.017, 0.028) * (0.6 + dirt) * (1.0 + 4.0 * shine), pow(1.0 - clamp(up, 0.0, 1.0), 5.0) * 0.85);
}
