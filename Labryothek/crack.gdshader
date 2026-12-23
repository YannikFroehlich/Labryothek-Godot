shader_type spatial;
render_mode cull_disabled, depth_prepass_alpha;
// Cracks that run through a wall of stone: dark lines along the borders of large cells, wider in some places and gone in others.

instance uniform float own = 0.0;

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float noise(vec2 p) {
	vec2 i = floor(p), f = smoothstep(0.0, 1.0, fract(p));
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

void fragment() {
	vec2 at = UV * vec2(1.0, 2.0) + own * 50.0;
	vec2 p = at * 1.7 + (vec2(noise(at * 7.0), noise(at * 7.0 + 30.0)) - 0.5) * 0.35 + (vec2(noise(at * 24.0), noise(at * 24.0 + 9.0)) - 0.5) * 0.1;
	vec2 i = floor(p);
	float one = 9.0, two = 9.0;
	for (int y = -2; y <= 2; y++) {
		for (int x = -2; x <= 2; x++) {
			vec2 c = i + vec2(float(x), float(y));
			float d = length(c + vec2(hash(c), hash(c + 31.0)) - p);
			two = d < one ? one : min(two, d);
			one = min(one, d);
		}
	}
	float there = smoothstep(0.42, 0.62, noise(at * 1.9 + 4.0)) * smoothstep(0.0, 0.08, min(UV.x, 1.0 - UV.x));
	float wide = 0.024 * there;
	float line = there > 0.02 ? 1.0 - smoothstep(wide * 0.4, wide, two - one) : 0.0;
	float damp = smoothstep(0.55, 0.85, noise(at * 1.3 + 17.0)) * 0.45 * smoothstep(0.0, 0.1, min(UV.x, 1.0 - UV.x)); // dark stains
	ALBEDO = mix(vec3(0.02, 0.024, 0.016), vec3(0.004), line);
	ROUGHNESS = 1.0;
	SPECULAR = 0.0;
	ALPHA = max(line * 0.95, damp);
}
