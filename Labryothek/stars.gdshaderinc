// Constellations: one star in every cell, and lines to some of the next ones.

float star_hash(vec2 p) {
	p = fract(p * vec2(0.1031, 0.1137));
	p += dot(p, p.yx + 33.33);
	return fract((p.x + p.y) * p.x * 37.0);
}

vec2 star_at(vec2 cell) {
	return cell + 0.2 + 0.6 * vec2(star_hash(cell + 5.1), star_hash(cell + 11.7));
}

float to_line(vec2 p, vec2 a, vec2 b) {
	vec2 along = b - a;
	return length(p - a - along * clamp(dot(p - a, along) / dot(along, along), 0.0, 1.0));
}

// How far it is to the nearest line and to the nearest star, both in cells. No other line can reach into a cell than those of its own star.
vec2 constellation(vec2 p) {
	vec2 cell = floor(p), here = star_at(cell);
	float line = 9.0;
	for (int i = 0; i < 4; i++) {
		vec2 way = i < 2 ? vec2(1.0, 0.0) : vec2(0.0, 1.0), low = i % 2 == 0 ? cell : cell - way;
		if (star_hash(low + way * 40.0 + 3.0) < 0.42) {
			line = min(line, to_line(p, star_at(low), star_at(low + way)));
		}
	}
	return vec2(line, length(p - here));
}

// A star with points, 1 where it is
float pointed(vec2 p, float size, float points, float soft) {
	float edge = size * (0.36 + 0.64 * pow(abs(cos(atan(p.x, p.y) * points * 0.5)), 6.0));
	return 1.0 - smoothstep(-soft, soft, length(p) - edge);
}
