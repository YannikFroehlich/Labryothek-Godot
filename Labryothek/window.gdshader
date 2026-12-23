shader_type spatial;
render_mode unshaded, shadows_disabled, fog_disabled;
// Old glass in lead, and the night outside. The view is worked out from the way one looks through the pane, so it stays far away
// when one walks past: sky, moon, mountains, a lake and a ruin at the horizon, two rows of firs close by that one looks over from higher floors.

instance uniform float own = 0.0;

const vec2 MOON = vec2(0.13, 0.27); // to the right and up, as angles
const vec3 MIST = vec3(0.10, 0.15, 0.25);

float hash(vec2 p) {
	p = fract(p * vec2(0.1031, 0.1137));
	p += dot(p, p.yx + 33.33);
	return fract((p.x + p.y) * p.x * 37.0);
}

float noise(vec2 p) {
	vec2 i = floor(p), f = smoothstep(0.0, 1.0, fract(p));
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

float fbm(vec2 p) {
	return noise(p) * 0.55 + noise(p * 2.1 + 7.3) * 0.3 + noise(p * 4.3 + 1.7) * 0.15;
}

// How much of a pixel is inside, for a distance that is negative there
float inside(float away, float pixel) {
	return clamp(0.5 - away / pixel, 0.0, 1.0);
}

// Firs side by side: the distance to the nearest edge, at a place on an upright plane
float firs(vec2 at, float wide, float low, float high, float row) {
	float best = at.y - low;
	for (float shift = 0.0; shift < 1.0; shift += 0.5) {
		float x = at.x / wide + shift, tree = floor(x), kind = hash(vec2(tree, row + shift * 8.0));
		float top = mix(low, high, 0.35 + 0.65 * kind) - at.y; // how far below the tip
		float branch = fract(top * (4.5 + 2.0 * kind)), twig = noise(vec2(at.x * 34.0, at.y * 20.0 + abs(x - tree - 0.5) * 30.0));
		float half_wide = top * 0.21 * (0.6 + 0.32 * branch + 0.3 * twig) + 0.004;
		best = min(best, max(abs(x - tree - 0.5 - (kind - 0.5) * 0.3) * wide - half_wide, -top));
	}
	return best;
}

float box(vec2 p, vec2 low, vec2 high) {
	vec2 d = max(low - p, p - high);
	return max(d.x, d.y);
}

vec3 outside(vec3 eye, vec3 way, float side, float pixel) {
	float ahead = max(way.z, 0.05);
	vec2 look = vec2(atan(way.x, ahead), way.y / length(way.xz)); // angles, 0 = the horizon
	float time = TIME;

	// Sky, stars, moon
	vec2 to_moon = look - MOON;
	float far = length(to_moon), halo = exp(-far * 7.0);
	vec3 color = mix(vec3(0.07, 0.115, 0.22), vec3(0.012, 0.022, 0.06), smoothstep(0.0, 0.7, look.y));
	vec2 grid = look * 42.0, star = floor(grid);
	float bright = hash(star + side * 31.0);
	vec2 place = fract(grid) - 0.3 - 0.4 * vec2(hash(star + 3.1), hash(star + 9.7));
	color += vec3(0.75, 0.85, 1.0) * smoothstep(0.8, 1.0, bright) * smoothstep(0.075, 0.0, length(place)) * (0.75 + 0.25 * sin(time * (1.0 + 3.0 * bright) + bright * 90.0));
	color += vec3(0.16, 0.23, 0.38) * halo;
	float disc = inside(far - 0.047, pixel);
	float seas = smoothstep(0.35, 0.7, fbm(to_moon * 34.0 + 5.0)), rim = clamp(far / 0.047, 0.0, 1.0);
	color = mix(color, vec3(1.25, 1.22, 1.1) * (1.0 - 0.33 * seas) * (1.0 - 0.3 * rim * rim), disc);

	// Clouds on a high flat layer, thin ones lit through beside the moon
	vec2 high = vec2(look.x, 1.0) / (max(look.y, 0.0) + 0.16);
	float cloud = smoothstep(0.42, 0.85, fbm(high * vec2(1.1, 0.8) + vec2(time * 0.012 + side * 13.0, 0.0))) * smoothstep(0.0, 0.12, look.y);
	color = mix(color, vec3(0.05, 0.075, 0.13) + vec3(0.42, 0.47, 0.55) * halo * (1.25 - cloud), cloud * 0.85);

	// Two chains of mountains, snow where the moon shines on them
	for (float chain = 0.0; chain < 2.0; chain++) {
		float x = look.x * (2.6 + chain * 1.6) + side * 17.0 + chain * 40.0;
		float ridge = (1.0 - abs(2.0 * noise(vec2(x, chain)) - 1.0)) * 0.6 + noise(vec2(x * 3.1, 4.0)) * 0.28 + noise(vec2(x * 9.0, 8.0)) * 0.12;
		float top = 0.01 + (0.17 - 0.07 * chain) * ridge;
		float snow = smoothstep(0.35, 0.65, noise(vec2(x * 7.0 + look.y * 60.0, look.y * 45.0)) + (look.y - top) * 9.0 + 0.35 * (1.0 - chain));
		vec3 rock = mix(vec3(0.045, 0.07, 0.13), vec3(0.17, 0.225, 0.34), snow) * (1.0 - 0.35 * chain);
		color = mix(color, mix(MIST * 0.9, rock, smoothstep(-0.02, 0.09, look.y)), inside(look.y - top, pixel));
	}

	// The lake, with the way of the moon on it
	float down = max(-look.y, 0.001);
	float waves = noise(vec2(look.x * 45.0, 14.0 * log(down + 0.02) + time * 0.4)) * 0.6 + noise(vec2(look.x * 110.0, 34.0 * log(down + 0.02) - time * 0.7)) * 0.4;
	float glitter = smoothstep(0.42, 0.72, waves + 0.12 * exp(-to_moon.x * to_moon.x * 900.0)) * exp(-to_moon.x * to_moon.x / (0.0012 + 0.012 * down));
	vec3 water = mix(MIST * 0.6, vec3(0.012, 0.022, 0.05), smoothstep(0.0, 0.14, down)) + vec3(0.03, 0.045, 0.075) * waves + vec3(0.85, 0.92, 1.0) * glitter;
	color = mix(color, water, inside(look.y, pixel));

	// The wooded shore on this side, deep below; from the ground the firs in front hide it
	vec2 shore = vec2(look.x + side, look.y) * 10.0;
	float wood = firs(shore, 0.4, -2.3 + 0.5 * noise(vec2(shore.x * 0.7, 3.0)), -1.35 + 0.6 * noise(vec2(shore.x * 0.7, 3.0)), 11.0);
	color = mix(color, mix(vec3(0.012, 0.02, 0.038), MIST * 0.55, fbm(shore * vec2(0.5, 1.2) + time * 0.02) * smoothstep(-1.2, -4.0, shore.y)), inside(wood, pixel * 10.0));

	// A ruin on a rock at the shore, someone has light
	vec2 at = (look - vec2(-0.17, 0.0)) * 10.0;
	float hill = max(at.y - 0.36 * exp(-at.x * at.x * 1.6) - 0.07 * noise(vec2(at.x * 6.0, 2.0)) + 0.04, -at.y - 0.07 - 0.1 * exp(-at.x * at.x));
	float ruin = min(box(at, vec2(-0.42, 0.0), vec2(0.4, 0.52 + 0.05 * step(0.5, fract(at.x * 8.0)))), box(at, vec2(-0.5, 0.0), vec2(-0.3, 0.88 - 0.2 * noise(vec2(at.x * 30.0, 1.0)))));
	ruin = min(ruin, box(at, vec2(0.1, 0.0), vec2(0.3, 1.02)));
	ruin = min(ruin, max(abs(at.x - 0.2) - (1.42 - at.y) * 0.34, 1.0 - at.y)); // its roof
	color = mix(color, vec3(0.02, 0.03, 0.06) + MIST * 0.25 * smoothstep(0.6, 0.0, at.y), inside(min(hill, ruin), pixel * 10.0));
	float lamp = min(box(at, vec2(0.175, 0.8), vec2(0.215, 0.88)), box(at, vec2(-0.13, 0.36), vec2(-0.1, 0.42)));
	color += vec3(1.0, 0.52, 0.16) * (inside(lamp, pixel * 10.0) * 1.1 + 0.1 * exp(-max(lamp, 0.0) * 22.0)) * (0.9 + 0.1 * sin(time * 7.0) * sin(time * 3.1));

	// Mist over the water, then two rows of firs with mist in between
	float drift = fbm(vec2(look.x * 4.0 + time * 0.02, look.y * 14.0));
	color = mix(color, MIST, 0.55 * drift * exp(-abs(look.y) * 26.0));
	for (float row = 0.0; row < 2.0; row++) {
		float reach = 15.0 - 8.5 * row;
		vec2 plane = (eye + way * (reach / ahead)).xy;
		plane.x += side * 50.0;
		float edge = firs(plane, 2.1 - 0.5 * row, -1.6 - row, 2.1 - 0.75 * row, row * 5.0 + side), size = pixel * reach * 1.2;
		vec3 fir = mix(vec3(0.022, 0.036, 0.066), vec3(0.004, 0.007, 0.014), row);
		fir += vec3(0.05, 0.075, 0.115) * smoothstep(0.35, 0.75, noise(plane * vec2(5.0, 13.0))) * smoothstep(-0.5, 0.0, edge) * (1.0 - 0.5 * row); // moonlight on the outer branches
		fir = mix(fir, MIST * (0.75 - 0.4 * row), smoothstep(0.9, -2.6, plane.y + 1.2 * fbm(plane * 0.45 + vec2(time * 0.03, row))) * 0.85);
		color = mix(color, fir, inside(edge, size));
	}
	return color;
}

void fragment() {
	vec2 p = vec2((UV.x - 0.5) * 0.38, (0.5 - UV.y)); // cells, from the middle
	// Two arcs that meet at the top
	float arch = length(vec2(abs(p.x) + 0.19, max(p.y - 0.17, 0.0))) - 0.38;
	vec2 slant = vec2(p.x + p.y * 0.6, p.x - p.y * 0.6) * 5.7 + 0.5;
	vec2 pane = floor(slant), from_lead = 0.5 - abs(fract(slant) - 0.5);
	float lead = min(from_lead.x, from_lead.y), soft = fwidth(slant.x) + 0.004;

	// The way one looks, seen from the wall: right, up, out
	mat3 wall = mat3(normalize(MODEL_MATRIX[0].xyz), normalize(MODEL_MATRIX[1].xyz), -normalize(MODEL_MATRIX[2].xyz));
	vec3 way = normalize(-(INV_VIEW_MATRIX * vec4(VIEW, 0.0)).xyz * wall), eye = CAMERA_POSITION_WORLD * wall;
	float pixel = max(length(fwidth(way)), 0.0004);
	float side = floor(dot(wall[2], vec3(1.0, 0.0, 2.0)) + 2.5);
	// Every pane sits a little crooked, and old glass has waves
	way.xy += (vec2(hash(pane + own * 9.0), hash(pane + 7.0)) - 0.5) * 0.018 + (vec2(noise(p * 26.0 + own * 9.0), noise(p * 26.0 + 40.0)) - 0.5) * 0.012;
	vec3 color = outside(eye, way, side, pixel);
	// Glass: slightly green, dirty towards the lead, and a breath of the room in it when seen from the side
	color *= mix(vec3(0.82, 0.93, 0.9), vec3(1.0), hash(pane + own * 3.0)) * (0.7 + 0.3 * smoothstep(0.0, 0.16, lead));
	color += vec3(0.05, 0.03, 0.015) * pow(1.0 - clamp(way.z, 0.0, 1.0), 3.0) * (0.5 + hash(pane + 2.0));
	color = mix(color, vec3(0.006) + vec3(0.03, 0.035, 0.045) * smoothstep(0.018, 0.0, lead), 1.0 - smoothstep(0.022, 0.022 + soft, lead));
	ALBEDO = mix(color, vec3(0.012, 0.012, 0.014), smoothstep(-0.004, 0.004, arch));
}
