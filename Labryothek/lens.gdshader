shader_type canvas_item;
// Over the whole picture, as if a camera had filmed it: it smears a little while the view turns, has grain, darker corners
// and the colours of film, bright lights bleed a little red into the dark around them. Close to the ghost the colours turn cold and leave;
// while it has its eye on you the picture narrows, ink runs in from the edges and beats with the heart.
// Only when it has you, the picture tears; earlier that would look like a stuttering game.

uniform sampler2D screen : hint_screen_texture, repeat_disable, filter_linear_mipmap;
uniform float film = 1.0;       // 0..1: how much of the film look
uniform vec2 sweep = vec2(0.0); // how far the picture moved while the shutter was open, in screens
uniform float amount = 0.0;     // fear
uniform float chill = 0.0;      // how close the ghost is
uniform float pulse = 0.0;      // the heart
uniform float gamma = 1.0;      // > 1: the dark parts become brighter, the bright ones hardly

const int SAMPLES = 8;

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453);
}

vec3 seen(vec2 uv, vec2 apart) {
	return vec3(textureLod(screen, uv + apart, 0.0).r, textureLod(screen, uv, 0.0).g, textureLod(screen, uv - apart, 0.0).b);
}

float dice(ivec2 p) { // whole numbers: the same on both sides of an edge
	int n = p.x * 374761393 + p.y * 668265263;
	n = (n ^ (n >> 13)) * 1274126177;
	return float((n ^ (n >> 16)) & 65535) / 65535.0;
}

float noise(vec2 p) {
	ivec2 i = ivec2(floor(p));
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(dice(i), dice(i + ivec2(1, 0)), f.x), mix(dice(i + ivec2(0, 1)), dice(i + ivec2(1, 1)), f.x), f.y);
}

// The picture out of focus, without the squares of the small copies
vec3 blurred(vec2 uv, float level, vec2 pixel) {
	vec2 far = pixel * exp2(level) * 0.6;
	return (textureLod(screen, uv + far * vec2(0.5, 1.0), level).rgb + textureLod(screen, uv + far * vec2(-1.0, 0.5), level).rgb
		+ textureLod(screen, uv + far * vec2(-0.5, -1.0), level).rgb + textureLod(screen, uv + far * vec2(1.0, -0.5), level).rgb) * 0.25;
}

void fragment() {
	float moment = floor(mod(TIME, 60.0) * 24.0);
	vec2 uv = SCREEN_UV;
	float line = floor(uv.y * 70.0);
	float torn = step(1.0 - 0.09 * smoothstep(0.85, 1.0, amount), hash(vec2(line, moment)));
	uv.x += torn * (hash(vec2(moment, line)) - 0.5) * 0.06 * amount;

	vec2 out_there = uv - 0.5;
	float far = dot(out_there, out_there) * 2.0; // 0 in the middle, 1 in the corners
	uv -= out_there * 0.03 * film * (1.0 - far);  // bulges a little, like through real glass
	vec2 apart = out_there * (0.016 * amount + 0.0035 * film * far);

	vec3 color;
	if (dot(sweep, sweep) < 1e-7) {
		color = seen(uv, apart);
	} else {
		color = vec3(0.0);
		float start = hash(FRAGCOORD.xy + moment); // each pixel elsewhere: grain instead of stripes
		for (int i = 0; i < SAMPLES; i++) {
			color += seen(uv + sweep * ((float(i) + start) / float(SAMPLES) - 0.5), apart);
		}
		color /= float(SAMPLES);
	}

	// An old lens: soft towards the corners, and light bleeds, first warm, then red
	float dull = film * smoothstep(0.35, 1.1, far) * 0.75;
	if (dull > 0.01) {
		color = mix(color, blurred(uv, 1.6, SCREEN_PIXEL_SIZE), dull);
	}
	vec3 near_light = blurred(uv, 3.5, SCREEN_PIXEL_SIZE), far_light = blurred(uv, 5.5, SCREEN_PIXEL_SIZE);
	float bleeds = max(max(near_light.r, near_light.g) - 0.35, 0.0), spreads = max(max(far_light.r, far_light.g) - 0.22, 0.0);
	color += film * (vec3(0.30, 0.13, 0.05) * bleeds + vec3(0.34, 0.09, 0.03) * spreads) * (1.0 - color);

	// Film: cold blue shadows, amber lights, a soft curve; close to the ghost only the cold is left
	float light = dot(color, vec3(0.2126, 0.7152, 0.0722));
	vec3 graded = mix(vec3(light), color, 0.84);
	graded = mix(graded, graded * graded * (3.0 - 2.0 * graded), 0.42) * 1.12;
	graded *= mix(vec3(0.74, 0.98, 1.24), vec3(1.06, 1.0, 0.88), smoothstep(0.02, 0.42, light));
	graded += vec3(0.002, 0.006, 0.013) * (1.0 - light); // never quite black
	color = mix(color, graded, film);
	color = mix(color, mix(vec3(dot(color, vec3(0.2126, 0.7152, 0.0722))), color, 0.45) * vec3(0.68, 0.78, 0.9), chill * 0.8);

	color += (hash(floor(FRAGCOORD.xy / 1.5) + moment) - 0.5) * 0.055 * film * (1.0 - 0.7 * light);
	color += (hash(floor(FRAGCOORD.xy / 2.0) + moment) - 0.5) * 0.09 * amount;
	color *= 1.0 - 0.42 * film * smoothstep(0.12, 1.05, far);
	color *= 1.0 - amount * smoothstep(0.3 - 0.05 * pulse, 0.85, length(out_there));
	// Ink that runs in from the edges, in veins
	if (amount > 0.05) {
		vec2 page = vec2(SCREEN_UV.x * SCREEN_PIXEL_SIZE.y / SCREEN_PIXEL_SIZE.x, SCREEN_UV.y);
		vec2 bent = page * 4.0 + 1.6 * vec2(noise(page * 3.0 + TIME * 0.11), noise(page * 3.0 + 20.0 - TIME * 0.09));
		float vein = 1.0 - abs(2.0 * noise(bent * 1.7) - 1.0), blot = noise(bent) * 0.55 + noise(bent * 3.1) * 0.28 + noise(bent * 8.3) * 0.17;
		vec2 border = 0.5 - abs(SCREEN_UV - 0.5);
		border.x *= SCREEN_PIXEL_SIZE.y / SCREEN_PIXEL_SIZE.x;
		float reach = (smoothstep(0.05, 1.0, amount) * 0.17 + 0.018 * pulse * amount) * (0.25 + 0.75 * blot + 0.8 * pow(vein, 5.0));
		float ink = smoothstep(0.0, 0.035, reach - min(border.x, border.y));
		float wet = ink * (1.0 - ink) * 4.0;
		color = mix(color, vec3(0.004, 0.005, 0.012), ink * 0.97) + vec3(0.05, 0.06, 0.09) * wet * vein;
	}
	COLOR = vec4(pow(max(color, vec3(0.0)), vec3(1.0 / gamma)), 1.0);
}
