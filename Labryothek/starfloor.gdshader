shader_type spatial;
// The floor of the observatory: dark polished stone, and the sky laid into it in brass, worn away where people walked.

#include "fire.gdshaderinc"
#include "stars.gdshaderinc"

varying vec3 at;

void vertex() {
	at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 p = at.xz, slab = floor(p), in_slab = min(fract(p), 1.0 - fract(p));
	float own = star_hash(slab + 0.5), soft = fwidth(p.x) + fwidth(p.y);
	// Stone with pale veins, each slab cut from another block
	vec3 block = vec3(p * (own < 0.5 ? 1.0 : -1.0) + own * 40.0, own * 9.0);
	float cloud = fire_noise(block * 2.3) * 0.6 + fire_noise(block * 7.0) * 0.4;
	float vein = pow(1.0 - abs(2.0 * fire_noise(vec3(block.xy * 1.7 + 0.5 * cloud, block.z)) - 1.0), 22.0);
	vec3 stone = mix(vec3(0.018, 0.024, 0.043), vec3(0.055, 0.068, 0.105), cloud * (0.7 + 0.6 * own)) + vec3(0.11, 0.12, 0.15) * vein * cloud;
	float joint = smoothstep(0.004 + soft, 0.004, min(in_slab.x, in_slab.y));
	stone *= 1.0 - 0.8 * joint;

	vec2 near = constellation(p * 0.9) / 0.9;
	float worn = smoothstep(0.30, 0.42, fire_noise(vec3(p * 1.3, 3.0)) * 0.7 + fire_noise(vec3(p * 9.0, 4.0)) * 0.3);
	vec2 from_star = p - star_at(floor(p * 0.9)) / 0.9;
	float size = 0.05 + 0.07 * star_hash(floor(p * 0.9) + 21.0);
	float inlay = max(smoothstep(0.0055 + soft, 0.0055, near.x) * 0.9, max(pointed(from_star, size, 8.0, 0.002 + 0.5 * soft), smoothstep(0.004 + soft, 0.004, abs(near.y - size * 1.12)))) * worn * (1.0 - joint);
	float scratched = fire_noise(vec3(p * vec2(90.0, 23.0), 2.0));
	ALBEDO = mix(stone, vec3(0.60, 0.42, 0.17) * (0.65 + 0.4 * scratched), inlay);
	METALLIC = 0.85 * inlay;
	ROUGHNESS = mix(0.34 + 0.3 * cloud + 0.3 * joint, 0.34 + 0.2 * scratched, inlay);
	SPECULAR = 0.5;
}
