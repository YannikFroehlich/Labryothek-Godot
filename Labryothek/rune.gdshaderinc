// Made-up letters: each seed picks four strokes between the points of a 2 x 3 grid.

float rune_random(float n) {
	return fract(sin(n * 91.345) * 47453.545);
}

float rune(vec2 p, float seed) {
	float d = 1.0;
	for (int i = 0; i < 4; i++) {
		float s = seed * 7.0 + float(i);
		vec2 a = vec2(0.28 + 0.44 * floor(rune_random(s) * 2.0), 0.18 + 0.32 * floor(rune_random(s + 0.3) * 3.0));
		vec2 b = vec2(1.0 - a.x, 0.18 + 0.32 * floor(rune_random(s + 0.6) * 3.0));
		if (i == 0) { // every letter has a stem
			a = vec2(a.x, 0.12);
			b = vec2(a.x, 0.88);
		}
		vec2 ab = b - a;
		d = min(d, length(p - a - ab * clamp(dot(p - a, ab) / dot(ab, ab), 0.0, 1.0)));
	}
	return 1.0 - smoothstep(0.045, 0.1, d);
}
