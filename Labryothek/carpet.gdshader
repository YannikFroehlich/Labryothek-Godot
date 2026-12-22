shader_type spatial;
// A worn rug: dark red with a border and a lozenge pattern, frayed at the edge.

uniform float size = 1.95; // of its side; the pattern keeps its scale

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float noise(vec2 p) {
	vec2 i = floor(p), f = smoothstep(0.0, 1.0, fract(p));
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

void fragment() {
	float scale = size / 1.95;
	vec2 p = abs(UV - 0.5) * 2.0, at = UV * scale;
	float edge = 1.0 - (1.0 - max(p.x, p.y)) * scale;
	if (edge > 0.985 - 0.03 * noise(at * 90.0))
		discard;
	vec2 tile = abs(fract(UV * floor(4.5 * scale) * 2.0 + UV) - 0.5);
	float lozenge = smoothstep(0.03, 0.0, abs(tile.x + tile.y - 0.38)) + step(tile.x + tile.y, 0.12);
	float border = step(0.8, edge) * step(edge, 0.83) + step(0.92, edge) * step(edge, 0.94);
	float inner = step(edge, 0.8);
	vec3 color = mix(vec3(0.02, 0.022, 0.035), vec3(0.07, 0.009, 0.011), inner);
	color = mix(color, vec3(0.17, 0.095, 0.035), clamp(lozenge * inner * 0.55 + border, 0.0, 1.0));
	float worn = smoothstep(0.45, 0.8, noise(at * 7.0) * 0.6 + noise(at * 23.0) * 0.4);
	ALBEDO = mix(color, vec3(0.07, 0.05, 0.04), worn * 0.7) * (0.75 + 0.5 * hash(floor(at * 420.0)));
	ROUGHNESS = 1.0;
	SPECULAR = 0.1;
}
