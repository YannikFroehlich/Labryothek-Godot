shader_type spatial;
// An old globe: brown land on yellowed seas, with lines of longitude and latitude.

float hash(vec3 p) {
	return fract(sin(dot(p, vec3(127.1, 311.7, 74.7))) * 43758.5453);
}

float noise(vec3 p) {
	vec3 i = floor(p), f = smoothstep(0.0, 1.0, fract(p));
	return mix(mix(mix(hash(i), hash(i + vec3(1, 0, 0)), f.x), mix(hash(i + vec3(0, 1, 0)), hash(i + vec3(1, 1, 0)), f.x), f.y),
			mix(mix(hash(i + vec3(0, 0, 1)), hash(i + vec3(1, 0, 1)), f.x), mix(hash(i + vec3(0, 1, 1)), hash(i + vec3(1, 1, 1)), f.x), f.y), f.z);
}

void fragment() {
	float round_it = UV.x * TAU, up = (UV.y - 0.5) * PI;
	vec3 p = vec3(cos(round_it) * cos(up), sin(up), sin(round_it) * cos(up));
	float height = noise(p * 1.9 + 3.0) * 0.6 + noise(p * 4.5) * 0.28 + noise(p * 11.0) * 0.12;
	float land = smoothstep(0.52, 0.535, height), coast = smoothstep(0.03, 0.0, abs(height - 0.527));
	vec3 color = mix(vec3(0.3, 0.24, 0.12), vec3(0.24, 0.12, 0.05), land);
	color = mix(color, vec3(0.13, 0.17, 0.07), land * smoothstep(0.58, 0.7, height));
	vec2 lines = abs(fract(UV * vec2(12.0, 6.0)) - 0.5);
	color *= 1.0 - 0.45 * max(coast, smoothstep(0.488, 0.495, max(lines.x, lines.y)));
	ALBEDO = color * (0.8 + 0.3 * noise(p * 30.0)) * COLOR.r;
	ROUGHNESS = 0.45;
}
