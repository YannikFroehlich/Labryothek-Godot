shader_type canvas_item;
// The ghost has the player: claws rip the picture open, darkness comes out of the cuts, and later burns away again.

uniform float age = 0.0;    // seconds
uniform float leaves = 2.1; // when it burns away
uniform float aspect = 1.78;
uniform vec3 claws;         // takes the place of all the red
uniform float pixels = 1.0;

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
	if (pixels > 1.0)
		p = (floor(p * 900.0 / pixels) + 0.5) * pixels / 900.0;
	float near = 9.0, across = 0.0, streak = 0.0;
	for (int i = 0; i < 4; i++) { // how far from a cut: < 0 inside
		float n = float(i) - 1.5, slow = clamp(age * 5.5 - float(i) * 0.12, 0.0, 1.0);
		if (slow <= 0.0)
			continue;
		slow = 1.0 - (1.0 - slow) * (1.0 - slow);
		float half_ = 0.47 - 0.035 * abs(n - 0.4), down = dot(p - vec2(n * 0.32, 0.0), vec2(-0.387, 0.922)) + 0.012 * n; // along the cut, from above to below
		float t = (down + half_) / (2.0 * half_ * slow); // as long as it is by now it has a point at both ends
		float middle = dot(p - vec2(n * 0.32, 0.0), vec2(0.922, 0.387)) + 0.05 * sin(down * 2.8 + n) + 0.004 * (noise(vec2(down * 22.0, n * 5.0)) - 0.5);
		float in_ = clamp(t, 0.0, 1.0);
		float wide = 0.046 * pow(max(0.0, sin(3.1416 * pow(in_, 0.75))), 1.15) * (0.7 + 0.6 * noise(vec2(down * 26.0, n * 7.0 + sign(middle) * 3.0)));
		float beyond = max(max(-t, t - 1.0), 0.0) * 2.0 * half_ * slow;
		float far = length(vec2(max(abs(middle) - wide, 0.0), beyond));
		float here = far > 0.0 ? far : abs(middle) - wide;
		if (here < near) {
			near = here;
			across = clamp(abs(middle) / max(wide, 0.001), 0.0, 1.0);
			streak = noise(vec2(middle * 260.0 + n * 13.0, down * 7.0));
		}
	}
	float cut = 1.0 - smoothstep(-0.003, 0.0015, near), rim = exp(-max(near, 0.0) * 55.0);
	float dark = smoothstep(0.18, 0.42, age + 0.25 * exp(-max(near, 0.0) * 6.0) - 0.03); // all of it by CaughtScreen.Dark
	float smoke = cloud(p * 2.6 + vec2(age * 0.12, -age * 0.35));
	vec3 deep = vec3(0.012, 0.004, 0.005) + vec3(0.17, 0.012, 0.008) * smoke * smoke * (1.2 - length(p));
	vec3 blood = mix(vec3(0.26, 0.007, 0.006), vec3(0.66, 0.03, 0.018), across * across) * (0.6 + 0.7 * streak); // deep in the middle, wet at the edges
	vec3 color = mix(vec3(0.5, 0.02, 0.01), deep, dark);
	color = mix(color + vec3(0.4, 0.02, 0.01) * rim * 0.6, blood, cut * mix(0.35, 0.85, dark));
	float alpha = max(max(dark, cut), rim * 0.7);

	float burnt = (age - leaves) * 1.5, rest = cloud(p * 3.2 + 5.0) + 0.25 * length(p);
	float edge = rest - burnt;
	color += vec3(1.0, 0.24, 0.05) * exp(-abs(edge) * 45.0) * step(leaves, age) * 1.2;
	COLOR = vec4(claws * color.r + vec3(0.0, color.gb), alpha * smoothstep(-0.01, 0.02, edge));
}
