shader_type fog;
// Cold mist that creeps over the floor around the player, in slow swathes.

uniform float thick = 1.0;
uniform float ground = 0.0;
uniform vec3 tint : source_color = vec3(0.62, 0.72, 0.9);

float hash(vec3 p) {
	p = fract(p * 0.1031);
	p += dot(p, p.zyx + 31.32);
	return fract((p.x + p.y) * p.z);
}

float noise(vec3 p) {
	vec3 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(mix(hash(i), hash(i + vec3(1, 0, 0)), f.x), mix(hash(i + vec3(0, 1, 0)), hash(i + vec3(1, 1, 0)), f.x), f.y),
		mix(mix(hash(i + vec3(0, 0, 1)), hash(i + vec3(1, 0, 1)), f.x), mix(hash(i + vec3(0, 1, 1)), hash(i + vec3(1, 1, 1)), f.x), f.y), f.z);
}

void fog() {
	float high = WORLD_POSITION.y - ground;
	vec3 p = WORLD_POSITION * vec3(1.1, 2.2, 1.1) + vec3(TIME * 0.09, -TIME * 0.05, TIME * 0.06);
	float swathes = smoothstep(0.38, 0.75, noise(p) * 0.65 + noise(p * 2.3 + 4.0) * 0.35);
	float low = exp(-max(high, 0.0) * 3.4) * step(-0.15, high);
	vec2 away = abs(UVW.xz - 0.5) * 2.0; // no edge where it ends
	DENSITY = thick * low * (0.12 + swathes) * (1.0 - smoothstep(0.6, 1.0, max(away.x, away.y)));
	ALBEDO = tint;
}
