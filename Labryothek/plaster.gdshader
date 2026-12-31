shader_type spatial;
// Old lime between the beams: uneven, stained by water, with cracks, and gone in places where the bricks show.

#include "fire.gdshaderinc"

instance uniform float own = 0.0;
uniform sampler2D photo : source_color, repeat_enable, filter_linear_mipmap_anisotropic; // of stone: its grain and fine cracks
uniform sampler2D relief : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;
varying vec2 at;

float height(vec2 p) {
	return fire_noise(vec3(p * 7.0, own * 40.0)) * 0.6 + fire_noise(vec3(p.yx * 19.0 + p * 6.0, own * 40.0)) * 0.3 + fire_noise(vec3(p * 47.0 + p.yx * 21.0, 1.0)) * 0.1;
}

const float THICK = 0.022; // the lime on the bricks

float broken(vec2 p) {
	return fire_noise(vec3(p * 1.7, own * 90.0)) * 0.6 + fire_noise(vec3(p * 5.0, own * 90.0)) * 0.27 + fire_noise(vec3(p * 17.0, own * 90.0)) * 0.13;
}

void vertex() {
	at = VERTEX.xy;
}

void fragment() {
	vec2 p = at;
	float here = height(p), e = 0.012;
#ifdef LIGHT // for weak graphics cards (Speed.cs): the photo alone makes it rough, and the lime has no thickness
	vec2 slope = vec2(0.0);
#else
	vec2 slope = vec2(height(p + vec2(e, 0.0)) - here, height(p + vec2(0.0, e)) - here) / e;
#endif
	float big = broken(p);
	float gone = smoothstep(0.655, 0.672, big), rim = smoothstep(0.625, 0.655, big) * (1.0 - gone);
	float damp = smoothstep(0.45, 0.75, fire_noise(vec3(p.x * 2.1, p.y * 0.8, own * 70.0 + 5.0))) * 0.55 + 0.35 * smoothstep(-0.55, -0.95, p.y);
	float crack = pow(1.0 - abs(2.0 * fire_noise(vec3(p * 3.1 + 0.25 * fire_noise(vec3(p * 9.0, 2.0)), own * 60.0)) - 1.0), 46.0) * smoothstep(0.35, 0.6, big);
	vec3 lime = mix(vec3(0.255, 0.215, 0.155), vec3(0.355, 0.31, 0.235), here);
	lime = mix(lime, vec3(0.17, 0.135, 0.085), damp) * (1.0 - 0.8 * crack);
	// The bricks behind it
	vec3 look = vec3(dot(VIEW, TANGENT), dot(VIEW, BINORMAL), max(dot(VIEW, NORMAL), 0.15));
	vec2 behind = p - look.xy / look.z * THICK * gone; // where the eye meets them
#ifdef LIGHT
	float side = 0.0;
#else
	float side = gone * smoothstep(0.668, 0.655, broken(behind)); // or first the broken edge of the lime
#endif
	vec2 brick = vec2(behind.x / 0.14, behind.y / 0.045);
	brick.x += 0.5 * mod(floor(brick.y), 2.0);
	vec2 joint = min(fract(brick), 1.0 - fract(brick)) * vec2(0.14, 0.045);
	float mortar = smoothstep(0.006, 0.002, min(joint.x, joint.y));
	vec3 wall = mix(vec3(0.21, 0.075, 0.045), vec3(0.30, 0.13, 0.08), fire_hash(vec3(floor(brick), own))) * (0.6 + 0.6 * here);
	wall = mix(wall, vec3(0.22, 0.19, 0.15), mortar);
	vec2 on = p * 0.45 + own * 7.0, fine = p.yx * 1.9 + own * 3.0;
	float grain = (0.8 + 0.2 * texture(photo, on).g / 0.19) * (0.75 + 0.25 * texture(photo, fine).g / 0.19);
	vec2 rough = (texture(relief, on).xy * 2.0 - 1.0) * 0.2 + (texture(relief, fine).xy * 2.0 - 1.0) * 0.4;
	lime *= grain * vec3(0.9, 0.92, 0.95);
	// Rounded bricks, some chipped; the lime above them is thick enough for a shadow
	vec2 in_brick = fract(brick) - 0.5, reach = 0.5 - abs(in_brick);
	vec2 round_ = sign(in_brick) * smoothstep(vec2(0.011), vec2(0.003), reach * vec2(0.14, 0.045)) * (1.0 - mortar);
	float pits = texture(photo, behind * 1.7 + floor(brick) * 0.37).g / 0.19;
	wall *= mix(0.45, 1.15, clamp(pits * 0.7, 0.0, 1.0)) * (1.0 - 0.6 * smoothstep(0.70, 0.668, big));
	wall = mix(wall, vec3(0.20, 0.165, 0.115) * grain, side);
	rough = mix(rough, (texture(relief, behind * 1.7 + floor(brick) * 0.37).xy * 2.0 - 1.0) * 1.1 + round_ * 0.8, gone);
	ALBEDO = mix(lime * (1.0 + 0.25 * rim), wall * 0.75, gone);
	ROUGHNESS = mix(0.95, 0.6, 0.5 * damp);
	SPECULAR = 0.3;
	vec3 bent = normalize(vec3(-slope * mix(0.016, 0.02, gone) - vec2(0.0, 0.7) * rim + rough, 1.0));
	NORMAL = normalize(TANGENT * bent.x + BINORMAL * bent.y + NORMAL * bent.z);
}
