shader_type spatial;
render_mode cull_disabled;
// An old map: coasts, mountains, a compass rose, lines of the winds and a route that ends at a red cross.

instance uniform float own = 0.0;

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float noise(vec2 p) {
	vec2 i = floor(p), f = smoothstep(0.0, 1.0, fract(p));
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

float cloud(vec2 p) {
	return noise(p) * 0.55 + noise(p * 2.1 + 7.0) * 0.28 + noise(p * 4.7 + 3.0) * 0.17;
}

float line(float d, float wide) {
	return 1.0 - smoothstep(wide, wide * 1.8, abs(d));
}

void fragment() {
	vec2 at = UV * vec2(1.3, 1.0), corner = min(UV, 1.0 - UV) * vec2(1.3, 1.0);
	float inside = min(corner.x, corner.y);
	if (inside < 0.012 + 0.02 * noise(at * 22.0 + own * 30.0)) {
		discard;
	}
	float stain = cloud(at * 3.0 + own * 11.0);
	vec3 paper = mix(vec3(0.55, 0.42, 0.24), vec3(0.33, 0.22, 0.1), smoothstep(0.35, 0.75, stain)) * mix(0.55, 1.0, smoothstep(0.0, 0.12, inside));
	vec3 ink = vec3(0.07, 0.035, 0.015);
	float land = cloud(at * 2.6 + own * 40.0) - 0.5;
	vec3 color = mix(paper * vec3(0.72, 0.85, 0.88), paper, smoothstep(-0.004, 0.004, land));
	float drawn = line(land, 0.006) + 0.45 * line(land + 0.03, 0.003) + 0.25 * line(land + 0.055, 0.003);
	// Mountains, one per cell where the land is high
	vec2 tile = fract(at * 15.0) - 0.5, cell = floor(at * 15.0);
	float high = cloud((cell + 0.5) / 15.0 * 2.6 + own * 40.0) - 0.5;
	if (high > 0.09) {
		float slope = tile.y - 0.3 + 0.0 * high, side = abs(tile.x) * 1.7;
		drawn += line(slope + 0.55 - side, 0.05) * step(-0.3, tile.y) * step(tile.y, 0.3) * step(abs(tile.x), 0.36);
	}
	// The compass rose and its winds
	vec2 rose = at - vec2(1.04, 0.74);
	float way = atan(rose.y, rose.x), far = length(rose);
	drawn += 0.3 * line(sin(way * 8.0) * far * 0.125, 0.0012) * smoothstep(0.1, 0.12, far);
	drawn += line(far - 0.085, 0.002) + step(far, 0.09 * pow(abs(cos(way * 2.0)), 5.0) + 0.012);
	drawn += line(inside - 0.055, 0.0025) + line(inside - 0.066, 0.0012);
	color = mix(color, ink, clamp(drawn, 0.0, 1.0) * 0.85 * step(0.05, inside));
	// The route
	float path = 0.35 + 0.14 * sin(at.x * 7.0 + own * 6.0);
	float route = line(at.y - path, 0.005) * step(0.45, fract(at.x * 17.0)) * step(0.16, at.x) * step(at.x, 0.8);
	vec2 cross_ = abs(at - vec2(0.83, 0.35 + 0.14 * sin(0.83 * 7.0 + own * 6.0)));
	route += step(abs(cross_.x - cross_.y), 0.008) * step(max(cross_.x, cross_.y), 0.03);
	ALBEDO = mix(color, vec3(0.35, 0.02, 0.012), clamp(route, 0.0, 1.0));
	ROUGHNESS = 0.95;
	SPECULAR = 0.1;
}
