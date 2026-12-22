shader_type spatial;
render_mode cull_disabled;
// A woven hanging: a tree full of stars over an open book, a border, a fringe. It hangs in folds and never quite still.

instance uniform float own = 0.0;

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float noise(vec2 p) {
	vec2 i = floor(p), f = smoothstep(0.0, 1.0, fract(p));
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

float fold(vec2 uv) {
	return (sin(uv.x * 19.0 + own * 9.0 + 0.5 * sin(uv.y * 3.0)) * 0.6 + sin(uv.x * 43.0 + uv.y * 2.0) * 0.25) * (0.25 + 0.75 * uv.y) + 0.35 * sin(TIME * 0.7 + own * 20.0 + uv.y * 2.5) * uv.y;
}

void vertex() {
	VERTEX.z += 0.016 + 0.012 * fold(UV);
	float slope = (fold(UV + vec2(0.01, 0.0)) - fold(UV - vec2(0.01, 0.0))) / 0.02;
	NORMAL = normalize(vec3(-slope * 0.02, 0.0, 1.0));
}

void fragment() {
	vec2 p = vec2((UV.x - 0.5) * 0.6, UV.y * 1.25); // cells; y goes down
	float side = min(0.3 - abs(p.x), min(p.y, 1.19 - p.y));
	if (p.y > 1.19 && (abs(fract(UV.x * 38.0) - 0.5) > 0.32 || p.y > 1.235 + 0.015 * hash(vec2(floor(UV.x * 38.0), own)))) {
		discard; // the fringe
	}
	vec3 ground = own < 0.34 ? vec3(0.085, 0.008, 0.012) : own < 0.67 ? vec3(0.01, 0.025, 0.07) : vec3(0.012, 0.045, 0.022);
	vec3 gold = vec3(0.3, 0.19, 0.05), color = ground;
	vec2 tile = abs(fract(vec2(p.x, p.y) * vec2(10.0, 10.0)) - 0.5);
	color = mix(color, ground * 1.9, smoothstep(0.05, 0.02, abs(tile.x + tile.y - 0.4)));

	// The tree
	vec2 t = vec2(abs(p.x), p.y);
	float trunk = step(t.x, 0.018 + 0.03 * smoothstep(0.68, 0.82, p.y)) * step(0.3, p.y) * step(p.y, 0.82);
	float boughs = 0.0;
	for (int i = 0; i < 5; i++) {
		float y = 0.32 + float(i) * 0.075, reach = 0.1 + float(i) * 0.02;
		boughs = max(boughs, (1.0 - smoothstep(0.004, 0.009, abs(t.y - y + t.x * 0.75 - t.x * t.x * 1.6))) * step(t.x, reach));
		boughs = max(boughs, step(length(t - vec2(reach, y - reach * 0.75 + reach * reach * 1.6)), 0.02));
	}
	color = mix(color, gold, max(trunk, boughs));
	// Stars around it, a crescent on top
	vec2 cell = floor(p * 13.0), star = fract(p * 13.0) - 0.5;
	float ray = atan(star.y, star.x);
	color = mix(color, gold * 1.3, step(length(star), 0.12 + 0.12 * cos(ray * 5.0)) * step(0.8, hash(cell + floor(own * 10.0))) * step(p.y, 0.7) * step(0.04, side));
	color = mix(color, gold * 1.4, step(length(p - vec2(0.0, 0.18)), 0.05) * step(0.042, length(p - vec2(0.018, 0.17))));
	// The book
	vec2 b = vec2(abs(p.x), p.y - 0.95 - 0.035 * cos(min(abs(p.x) * 16.0, 3.14159)));
	float book = step(b.x, 0.15) * step(abs(b.y), 0.055);
	color = mix(color, vec3(0.36, 0.29, 0.18) * (0.6 + 0.4 * step(0.35, fract(b.y * 90.0))) * step(0.006, b.x), book);

	float border = step(side, 0.05);
	color = mix(color, gold * (0.45 + 0.55 * step(0.5, fract((p.x + p.y) * 22.0))), border * step(0.012, side) * step(side, 0.042));
	color = mix(color, gold, step(p.y, 0.02) + step(1.19, p.y));
	float weave = 0.75 + 0.25 * sin(p.x * 1500.0) * sin(p.y * 1500.0);
	float worn = smoothstep(0.5, 0.85, noise(p * 9.0 + own * 20.0) * 0.6 + noise(p * 31.0) * 0.4);
	ALBEDO = mix(color, vec3(0.09, 0.075, 0.055), worn * 0.55) * weave;
	ROUGHNESS = 1.0;
	SPECULAR = 0.05;
}
