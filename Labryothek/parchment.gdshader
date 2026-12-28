shader_type canvas_item;
// An old page with worn edges, a golden frame with ornaments in its corners and, for a new best time, a seal of wax.
// Its colours come from Interface/interface.json.

uniform vec2 size = vec2(700, 480);
uniform float pressed = 0.0; // the seal
uniform vec3 paper;
uniform vec3 paper_dark;
uniform vec3 paper_frame;
uniform vec3 seal;
uniform float paper_ornaments = 1.0;
uniform float paper_grid = 0.0;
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

float line(float d, float wide) {
	return 1.0 - smoothstep(wide - 0.7, wide + 0.7, abs(d));
}

float wax(vec2 s) { // how high it is
	float far = length(s), way = atan(s.y, s.x), edge = 43.0 + 2.5 * sin(way * 7.0) + 2.0 * sin(way * 4.0 + 1.0), star = 17.0 + 8.0 * cos(way * 5.0 + 1.5708);
	return smoothstep(edge, edge - 9.0, far) - 0.6 * smoothstep(33.0, 29.0, far) + 0.55 * smoothstep(star + 2.0, star - 2.0, far);
}

void fragment() {
	vec2 at = pixels > 1.0 ? (floor(UV * size / pixels) + 0.5) * pixels : UV * size, corner = min(at, size - at); // from the nearest corner
	float inside = min(corner.x, corner.y);
	float worn = paper_ornaments * (5.0 * noise(at * 0.045) + 3.0 * noise(at * 0.17));
	float page = smoothstep(-0.8, 0.8, inside - worn);
	float stain = noise(at * 0.007) * 0.6 + noise(at * 0.03) * 0.25 + noise(at * vec2(0.5, 0.06)) * 0.15;
	vec3 color = mix(paper, paper_dark, stain * 0.75);
	color *= mix(1.0 - 0.5 * paper_ornaments, 1.0, smoothstep(0.0, 55.0, inside - worn));
	if (paper_grid > 0.0) {
		vec2 away = abs(fract((at - 0.5 * size) / paper_grid + 0.5) - 0.5) * paper_grid; // from the nearest line
		color = mix(color, paper_frame, 0.28 * max(line(away.x, 0.6 * pixels), line(away.y, 0.6 * pixels)));
	}

	float straight = max(line(inside - 24.0, 1.8 * pixels), line(inside - 31.0, 0.8)), frame = straight;
	vec2 c = corner - 24.0;
	float round_ = length(c);
	frame *= smoothstep(43.0, 45.0, round_); // the corners are free for the ornament
	frame = max(frame, line(round_ - 44.0, 1.6) * step(0.0, min(c.x, c.y)));
	float turn = atan(c.y, c.x) - 0.7854;
	frame = max(frame, (1.0 - smoothstep(-0.8, 0.8, round_ - 30.0 * pow(abs(cos(turn * 2.0)), 3.0))) * step(-6.0, min(c.x, c.y)));
	frame = mix(straight, frame, paper_ornaments);
	color = mix(color, paper_frame * mix(1.0, 0.8 + 0.5 * noise(at * 0.05), paper_ornaments), frame * 0.92);
	COLOR = vec4(color, page);

	vec2 s = at - (size - vec2(92.0, 88.0));
	float far = length(s), way = atan(s.y, s.x), edge = 43.0 + 2.5 * sin(way * 7.0) + 2.0 * sin(way * 4.0 + 1.0), height = wax(s);
	float slope = wax(s + vec2(1.0, 0.0)) + wax(s + vec2(0.0, 1.0)) - 2.0 * height;
	vec3 red = seal * (0.6 + 0.6 * height) + (seal * 0.6 + 0.07) * clamp(slope * 3.0, -0.5, 1.0);
	COLOR = mix(COLOR, vec4(red, 1.0), smoothstep(edge + 0.8, edge - 0.8, far) * pressed);
}
