// Fire as a cloud of heat instead of a picture: seen from every side it looks like fire, and it has no edge.
// It stands on the origin and is 1 high. t = seconds, own = another fire with the same rules.

float fire_hash(vec3 p) {
	p = fract(p * vec3(0.1031, 0.1030, 0.0973));
	p += dot(p, p.yxz + 33.33);
	return fract((p.x + p.y) * p.z);
}

uniform sampler3D fire_dice : repeat_enable, filter_linear; // 64 random numbers each way, from Dice in Speed.cs: one look instead of eight sums

float fire_noise(vec3 p) {
	vec3 i = floor(p), f = p - i;
	return textureLod(fire_dice, (i + f * f * (3.0 - 2.0 * f) + 0.5) / 64.0, 0.0).r;
}

float fire_heat(vec3 q, float t, float own) {
	float y = q.y;
	if (y <= 0.0 || y >= 1.0) {
		return 0.0;
	}
	float room = 0.1 + 0.62 * y; // it is never wider than that
	if (dot(q.xz, q.xz) > room * room) {
		return 0.0;
	}
	// Noise is dear and never above 1: as soon as even that could not bring any heat here, there is none
	float wide = 0.31 * pow(y + 0.015, 0.36) * pow(1.0 - y, 0.85) + 0.004, torn = 2.5 * smoothstep(0.02, 0.75, y), sways = 0.62 * y * sqrt(y);
	float most = (1.001 + 0.38 * torn) * wide; // how far from the middle there can be any
	if (length(q.xz) > most + 0.7072 * sways) {
		return 0.0;
	}
	// Large swathes push it about, more the higher it gets; small ones tear its rim into tongues
	vec3 swathe = vec3(q.x * 2.6, y * 2.3 - t * 1.75, q.z * 2.6) + own;
	q.xz += (vec2(fire_noise(swathe), fire_noise(swathe + 31.7)) - 0.5) * sways;
	float out_there = length(q.xz);
	if (out_there > most) {
		return 0.0;
	}
	float tongues = fire_noise(vec3(q.x * 7.5, y * 4.2 - t * 3.6, q.z * 7.5) + own) * 0.65;
	if (1.001 - out_there / wide + (tongues + 0.35 - 0.62) * torn < 0.0) {
		return 0.0;
	}
	tongues += fire_noise(vec3(q.x * 15.0, y * 8.0 - t * 6.0, q.z * 15.0) + own) * 0.35;
	float heat = 1.0 - out_there / wide + (tongues - 0.62) * torn;
	return clamp(heat, 0.0, 1.0) * smoothstep(0.0, 0.07, y);
}

// What one sees of it along a line; the colour is multiplied by the alpha already.
// trail: where the fire of each fifth of its height is blown to
// sight: how far one sees
vec4 fire_seen(vec3 from, vec3 way, float sight, float t, float own, vec3 trail[5]) {
	// Only where it can be: a slanting column round the trail
	float reach = 0.0; // turning whirls it round, so the middle can be further off than the tip
	for (int i = 0; i < 5; i++) {
		reach = max(reach, distance(trail[i].xz, trail[4].xz * 0.5));
	}
	reach += 0.42;
	vec2 off = from.xz - trail[4].xz * 0.5;
	float a = max(dot(way.xz, way.xz), 1e-5), b = dot(off, way.xz), c = dot(off, off) - reach * reach, root = b * b - a * c;
	if (root <= 0.0) {
		return vec4(0.0);
	}
	root = sqrt(root);
	float near = max(0.0, (-b - root) / a), far = (-b + root) / a, start = near;
	float up = abs(way.y) < 1e-4 ? 1e-4 : way.y;
	vec2 storeys = vec2(-from.y, 1.0 - from.y) / up;
	near = max(near, min(storeys.x, storeys.y));
	far = min(min(far, max(storeys.x, storeys.y)), sight);
	if (far <= near) {
		return vec4(0.0);
	}
	// No more steps than the way through it needs, and always at the same depths of the column: otherwise its thin tip shows stripes
#ifdef LIGHT // for weak graphics cards (Speed.cs)
	float stride = max(0.075, (far - near) / 10.0);
#else
	float stride = max(0.042, (far - near) / 19.0);
#endif
	vec3 light = vec3(0.0);
	float smoke = 0.0;
	for (int i = int((near - start) / stride); start + float(i) * stride < far; i++) {
		vec3 q = from + way * (start + (float(i) + 0.5) * stride);
		float high = clamp(q.y, 0.0, 0.9999) * 4.0;
		int k = int(high);
		q.xz -= mix(trail[k], trail[min(k + 1, 4)], fract(high)).xz;
		float heat = fire_heat(q, t, own);
		if (heat > 0.0) {
			float hot = heat * (1.25 - 0.75 * q.y);
			vec3 glow = mix(vec3(1.0, 0.10, 0.008), mix(vec3(1.0, 0.33, 0.035), vec3(1.0, 0.66, 0.24), smoothstep(0.35, 0.95, hot)), smoothstep(0.04, 0.42, hot));
			glow = mix(vec3(0.12, 0.16, 0.6), glow, smoothstep(0.02, 0.13, q.y + 0.04 * hot)); // blue where it leaves the wick
			light += glow * hot * hot * stride * 13.0;
			smoke += heat * stride * 2.4;
		}
	}
	return vec4(light, clamp(smoke, 0.0, 0.55));
}
