shader_type spatial;
render_mode cull_disabled, shadows_disabled;
// The water in the cellar: dark, shallow, never quite still, with rings where somebody steps.

uniform float now;
uniform vec3 step_at = vec3(-99.0); // x, when, z

varying vec3 place;

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}

float high(vec2 p) {
	float h = 0.6 * noise(p * 2.1 + now * vec2(0.13, 0.09)) + 0.4 * noise(p * 4.7 - now * vec2(0.11, 0.21));
	float age = now - step_at.y, far = distance(p, step_at.xz);
	if (age >= 0.0 && age < 2.5) {
		h += 0.9 * sin(far * 24.0 - age * 13.0) * exp(-age * 1.8) * smoothstep(0.35, 0.0, abs(far - age * 0.7));
	}
	return h;
}

void vertex() {
	place = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 p = place.xz;
	float h = high(p);
	const float by = 0.03;
	vec2 slope = vec2(high(p + vec2(by, 0.0)) - h, high(p + vec2(0.0, by)) - h) / by;
	NORMAL = normalize((VIEW_MATRIX * vec4(normalize(vec3(-slope.x * 0.07, 1.0, -slope.y * 0.07)), 0.0)).xyz);
	ALBEDO = vec3(0.012, 0.03, 0.028);
	ROUGHNESS = 0.08;
	SPECULAR = 0.75;
	float facing = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
	ALPHA = mix(0.93, 0.62, facing);
}
