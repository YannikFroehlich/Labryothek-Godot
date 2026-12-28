shader_type canvas_item;
// Behind the page of the victory: slow golden rays from its middle and dust that sinks through them.

uniform float aspect = 1.78;
uniform vec3 glory;
uniform float pixels = 1.0;

float hash(vec2 p) {
	vec3 q = fract(vec3(p.xyx) * 0.1031);
	q += dot(q, q.yzx + 33.33);
	return fract((q.x + q.y) * q.z);
}

void fragment() {
	vec2 p = (UV - vec2(0.5, 0.44)) * vec2(aspect, 1.0);
	if (pixels > 1.0)
		p = (floor(p * 900.0 / pixels) + 0.5) * pixels / 900.0;
	float t = mod(TIME, 600.0), far = length(p), angle = atan(p.y, p.x);
	float rays = pow(0.5 + 0.5 * sin(angle * 9.0 + t * 0.11), 2.0) * 0.6 + pow(0.5 + 0.5 * sin(angle * 14.0 - t * 0.17 + 1.0), 3.0) * 0.4;
	float light = rays * exp(-far * 1.9) * 0.85 + 0.45 * exp(-far * far * 5.0);
	float dust = 0.0;
	for (int i = 0; i < 4; i++) {
		float n = float(i), size = 9.0 + 5.0 * n;
		vec2 q = p * size + vec2(0.5 * sin(t * 0.4 + n * 2.0), -t * (0.5 + 0.18 * n)), cell = floor(q);
		vec2 spot = vec2(hash(cell + n * 31.0), hash(cell + n * 57.0 + 9.0)) * 0.7 + 0.15;
		float own = hash(cell + 77.0 + n);
		dust += step(0.62, own) * smoothstep(0.075, 0.0, length(fract(q) - spot)) * pow(0.5 + 0.5 * sin(t * (1.5 + 3.0 * own) + own * 40.0), 2.0);
	}
	COLOR = vec4(glory * (light + dust * 1.3) + vec3(0.02, 0.01, 0.005), clamp(0.62 + 0.3 * far + light * 0.2 + dust, 0.0, 0.95));
}
