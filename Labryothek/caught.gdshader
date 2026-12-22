shader_type canvas_item;
// The ghost has the player: claws rip the picture open, darkness comes out of the cuts, and later burns away again.

uniform float age = 0.0;    // seconds
uniform float leaves = 2.1; // when it burns away
uniform float aspect = 1.78;

float hash(vec2 p) {
	vec3 q = fract(vec3(p.xyx) * 0.1031);
	q += dot(q, q.yzx + 33.33);
	return fract((q.x + q.y) * q.z);
}

float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

float cloud(vec2 p) {
	return noise(p) * 0.55 + noise(p * 2.1 + 3.7) * 0.3 + noise(p * 4.3 + 9.1) * 0.15;
}

void fragment() {
	vec2 p = (UV - 0.5) * vec2(aspect, 1.0);
	float near = 9.0;
	for (int i = 0; i < 4; i++) { // how deep in a cut: < 0 inside
		float n = float(i) - 1.5, slow = clamp(age * 5.5 - float(i) * 0.12, 0.0, 1.0);
		float along = 0.5 - p.y * 0.95 - p.x * 0.22; // from below to above
		along = 1.0 - along;
		float middle = p.x + p.y * 0.42 - n * (0.3 + 0.05 * sin(along * 3.0)) + 0.06 * sin(along * 2.6 + n);
		float length_ = 0.86 - 0.1 * abs(n);
		float t = (along - 0.5) / length_ + 0.5;
		float wide = 0.034 * sqrt(max(0.0, sin(3.1416 * clamp(t, 0.0, 1.0)))) * (1.0 + 0.5 * noise(vec2(along * 30.0, n * 7.0))) * step(t, slow) * (0.6 + 0.4 * slow);
		near = min(near, wide > 0.001 ? abs(middle) - wide : 9.0);
	}
	float cut = 1.0 - smoothstep(-0.006, 0.002, near), rim = exp(-max(near, 0.0) * 55.0) * step(near, 5.0);
	float dark = smoothstep(0.18, 0.42, age + 0.25 * exp(-max(near, 0.0) * 6.0) - 0.1);
	float smoke = cloud(p * 2.6 + vec2(age * 0.12, -age * 0.35));
	vec3 deep = vec3(0.012, 0.004, 0.005) + vec3(0.17, 0.012, 0.008) * smoke * smoke * (1.2 - length(p));
	vec3 blood = vec3(0.42, 0.018, 0.012) * (0.55 + 0.75 * noise(p * vec2(60.0, 9.0)));
	vec3 color = mix(vec3(0.5, 0.02, 0.01), deep, dark);
	color = mix(color + vec3(0.4, 0.02, 0.01) * rim * 0.6, blood, cut * mix(0.35, 0.85, dark));
	float alpha = max(max(dark, cut), rim * 0.7);

	float burnt = (age - leaves) * 1.5, rest = cloud(p * 3.2 + 5.0) + 0.25 * length(p);
	float edge = rest - burnt;
	color += vec3(1.0, 0.24, 0.05) * exp(-abs(edge) * 45.0) * step(leaves, age) * 1.2;
	COLOR = vec4(color, alpha * smoothstep(-0.01, 0.02, edge));
}
