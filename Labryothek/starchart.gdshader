shader_type spatial;
render_mode cull_disabled;
// A map of the sky on old blue paper: circles, hours and constellations in gold, somebody counted along with a red pen.

#include "fire.gdshaderinc"
#include "stars.gdshaderinc"

instance uniform float own = 0.0;

float line(float d, float wide, float soft) {
	return 1.0 - smoothstep(wide, wide + soft, abs(d));
}

void fragment() {
	vec2 at = UV * vec2(1.3, 1.0), corner = min(UV, 1.0 - UV) * vec2(1.3, 1.0);
	float inside = min(corner.x, corner.y), soft = fwidth(at.x) + fwidth(at.y) + 0.001;
	if (inside < 0.006 + 0.04 * fire_noise(vec3(at * 19.0, own * 30.0)) * fire_noise(vec3(at * 5.0, own * 30.0 + 4.0))) {
		discard;
	}
	float stain = fire_noise(vec3(at * 3.0, own * 11.0)) * 0.65 + fire_noise(vec3(at * 13.0, own * 11.0)) * 0.35;
	vec3 paper = mix(vec3(0.022, 0.036, 0.095), vec3(0.052, 0.068, 0.125), stain) * mix(0.5, 1.0, smoothstep(0.0, 0.1, inside));
	paper = mix(paper, vec3(0.16, 0.13, 0.085), smoothstep(0.62, 0.78, stain) * 0.55);
	vec2 p = at - vec2(0.65, 0.5);
	float far = length(p), way = atan(p.y, p.x);
	// Rims with the hours, the pole and the way of the sun
	float drawn = line(far - 0.44, 0.0022, soft) + line(far - 0.405, 0.0012, soft) + 0.7 * line(far - 0.27, 0.001, soft) + 0.7 * line(far - 0.14, 0.001, soft) + 0.8 * line(length(p - vec2(0.05, 0.03)) - 0.24, 0.0015, soft);
	drawn += step(abs(far - 0.4225), 0.0175) * line(sin(way * 36.0) * far / 36.0, 0.0012, soft) + 0.5 * step(far, 0.405) * step(0.03, far) * line(sin(way * 6.0) * far / 6.0, 0.0006, soft);
	float sky = step(far, 0.4);
	vec2 near = constellation(at * 9.0 + floor(own * 50.0)) / 9.0;
	vec2 cell = floor(at * 9.0 + floor(own * 50.0));
	drawn += sky * (0.55 * line(near.x, 0.0008, soft) + 1.3 * line(near.y, 0.003 + 0.006 * star_hash(cell + 21.0), soft));
	vec3 color = mix(paper, vec3(0.56, 0.40, 0.16) * (0.7 + 0.5 * stain), clamp(drawn, 0.0, 1.0) * 0.9);
	// Counted: a red stroke beside every other star
	float stroke = sky * step(0.5, star_hash(cell + 31.0)) * line(near.y - 0.021, 0.0012, soft) * step(0.0, sin(way * 3.0 + own * 9.0));
	ALBEDO = mix(color, vec3(0.42, 0.03, 0.015), clamp(stroke, 0.0, 1.0));
	ROUGHNESS = 0.9;
	SPECULAR = 0.15;
}
