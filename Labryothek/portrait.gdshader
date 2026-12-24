shader_type spatial;
// Old paintings nobody wants to look at for long: a woman in black hair, somebody in a hood, a thing that screams, a child without eyes
// that weeps. Their eyes follow whoever walks by. Cracked varnish over everything.

uniform sampler2D sheet : source_color, filter_linear_mipmap_anisotropic; // 4 x 3 pictures, see Sculpting/paintings.py
instance uniform float kind = 0.0; // 0..3: these portraits, then the pictures of the sheet
instance uniform float own = 0.0;

varying vec3 eye; // the camera, seen from the painting: x to the right, y up

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float noise(vec2 p) {
	vec2 i = floor(p), f = smoothstep(0.0, 1.0, fract(p));
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

float cloud(vec2 p) {
	return noise(p) * 0.55 + noise(p * 2.3 + 7.0) * 0.3 + noise(p * 5.1 + 3.0) * 0.15;
}

float blob(vec2 p, vec2 at, vec2 size, float soft) {
	return 1.0 - smoothstep(1.0 - soft, 1.0 + soft, length((p - at) / size));
}

// Distance to the nearest crack in the varnish
float crack(vec2 p) {
	vec2 i = floor(p);
	float one = 9.0, two = 9.0;
	for (int y = -1; y <= 1; y++) {
		for (int x = -1; x <= 1; x++) {
			vec2 c = i + vec2(float(x), float(y));
			float d = length(c + vec2(hash(c), hash(c + 31.0)) - p);
			two = d < one ? one : min(two, d);
			one = min(one, d);
		}
	}
	return two - one;
}

void vertex() {
	eye = (inverse(MODEL_MATRIX) * vec4(CAMERA_POSITION_WORLD, 1.0)).xyz;
}

void fragment() {
	if (kind > 3.5) {
		float at = floor(kind - 3.5);
		vec2 one = clamp(UV, 0.012, 0.988);
		vec3 painted = textureGrad(sheet, (vec2(mod(at, 4.0), floor(at / 4.0)) + one) / vec2(4.0, 3.0), dFdx(UV) / vec2(4.0, 3.0), dFdy(UV) / vec2(4.0, 3.0)).rgb;
		float split = 1.0 - smoothstep(0.0, 0.05 + fwidth(UV.x) * 10.0, crack(UV * vec2(12.0, 14.0) + own * 13.0));
		painted *= 1.0 - 0.45 * split * smoothstep(0.35, 0.7, cloud(UV * 3.5 + own * 3.0));
		ALBEDO = painted * 0.62;
		ROUGHNESS = 0.5 + 0.25 * split;
		SPECULAR = 0.25;
	} else {
		vec2 p = vec2(UV.x - 0.5, 0.5 - UV.y) * vec2(1.2, 1.6) + vec2(0.02, 0.07); // the middle is 0, up is +
		vec2 q = p + (vec2(cloud(p * 5.0 + own * 9.0), cloud(p * 5.0 + 40.0 + own * 9.0)) - 0.5) * 0.09; // the brush
		float strokes = noise(vec2(q.x * 9.0 + q.y * 4.0, q.y * 34.0 - q.x * 9.0) + own * 20.0);

		vec3 color = mix(vec3(0.012, 0.014, 0.01), vec3(0.075, 0.055, 0.03), cloud(q * 2.0 + own * 5.0) * smoothstep(1.2, 0.1, length(p - vec2(-0.1, 0.25))));
		bool hood = kind > 0.5 && kind < 1.5, scream = kind > 1.5 && kind < 2.5, child = kind > 2.5;
		vec2 head = vec2(0.02, child ? 0.08 : 0.2), size = child ? vec2(0.27, 0.32) : scream ? vec2(0.25, 0.46) : vec2(0.25, 0.36);

		vec3 cloth = hood ? vec3(0.05, 0.008, 0.008) : child ? vec3(0.13, 0.12, 0.1) : vec3(0.014, 0.013, 0.016);
		float body = max(blob(q, vec2(0.02, -1.12), vec2(0.62, 0.98), 0.05), blob(q, vec2(0.02, -0.3), vec2(0.13, 0.32), 0.1));
		color = mix(color, cloth * (0.5 + strokes), body);
		float hair = scream ? 0.0 : blob(q, head + vec2(0.0, hood ? 0.07 : 0.05), size * (hood ? vec2(1.65, 1.5) : vec2(1.35, 1.28)), 0.05);
		if (kind < 0.5) { // long and straight
			hair = max(hair, step(q.y, head.y) * smoothstep(0.37, 0.33, abs(q.x - 0.02)) * smoothstep(-0.75, -0.55, q.y));
		}
		color = mix(color, (hood ? cloth : vec3(0.012, 0.01, 0.009)) * (0.4 + 1.2 * strokes), hair);

		// The face, lit from the upper left
		float face = blob(q, head, size, 0.07);
		vec3 skin = mix(vec3(0.16, 0.13, 0.085), vec3(0.36, 0.32, 0.23), smoothstep(0.3, -0.25, q.x - head.x + 0.35 * (head.y - q.y))) * (0.72 + 0.5 * strokes);
		skin *= hood ? 0.06 : 1.0;
		skin *= 1.0 - 0.55 * blob(vec2(abs(q.x - head.x), q.y), vec2(size.x * 0.75, head.y - size.y * 0.35), vec2(0.07, 0.17), 0.7); // hollow cheeks
		skin *= 1.0 - 0.4 * blob(q, head + vec2(0.035, -0.04), vec2(0.022, 0.1), 0.8); // the nose
		color = mix(color, skin, face);

		vec2 side = vec2(abs(q.x - head.x) - size.x * 0.42, q.y - head.y - size.y * 0.12);
		float socket = blob(side, vec2(0.0), scream ? vec2(0.085, 0.1) : vec2(0.078, child ? 0.075 : 0.055), 0.45);
		color = mix(color, vec3(0.006, 0.004, 0.004), socket * face * (hood ? 0.0 : 0.96));
		if (child) { // it weeps
			float tear = smoothstep(0.017, 0.008, abs(side.x + 0.012 * sin(q.y * 30.0))) * step(side.y, 0.0) * smoothstep(-0.42, -0.2, side.y);
			color = mix(color, vec3(0.012, 0.006, 0.006), tear * face * 0.9);
		}
		vec2 lips = q - head - vec2(0.0, -size.y * (scream ? 0.52 : 0.58));
		float mouth = scream ? blob(lips, vec2(0.0), vec2(0.075, 0.17), 0.2) : smoothstep(0.014, 0.004, abs(lips.y - (child ? 0.5 : -0.4) * lips.x * lips.x * 4.0)) * smoothstep(0.1, 0.07, abs(lips.x));
		color = mix(color, vec3(0.014, 0.003, 0.003), mouth * face * (hood ? 0.0 : 0.95));

		// A glint deep in the sockets that turns to whoever looks
		vec2 gaze = clamp(eye.xy / max(eye.z, 0.15), vec2(-1.6), vec2(1.6)) * vec2(0.022, 0.014);
		vec2 at = vec2(p.x - head.x - sign(p.x - head.x) * size.x * 0.42, p.y - head.y - size.y * 0.12) - gaze;
		float glint = smoothstep(0.017, 0.006, length(at)) * (child ? 0.0 : 1.0);
		vec3 shine = hood ? vec3(0.75, 0.1, 0.02) : vec3(0.7, 0.66, 0.5);
		color = mix(color, shine, glint * 0.9);

		float line = 1.0 - smoothstep(0.0, 0.05 + fwidth(p.x) * 10.0, crack(p * 10.0 + own * 13.0));
		color *= 1.0 - 0.5 * line * smoothstep(0.35, 0.7, cloud(p * 2.5 + own * 3.0));
		color *= 1.0 - 0.6 * smoothstep(0.55, 1.05, length((p - vec2(0.02, 0.07)) * vec2(1.5, 1.15)));
		ALBEDO = color;
		EMISSION = shine * glint * (hood ? 0.5 : 0.12);
		ROUGHNESS = 0.55 + 0.25 * line;
		SPECULAR = 0.25;
	}
}
