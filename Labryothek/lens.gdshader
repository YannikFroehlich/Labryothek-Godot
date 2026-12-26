shader_type canvas_item;
// Over the whole picture, as if somebody had filmed it with an old lens: it smears a little while the view turns, is soft and dark in the
// corners, has grain and the colours of film, and flames glow beyond their edge. Close to the ghost the colours turn cold and leave;
// while it has its eye on you the picture narrows, ink runs in from the edges and beats with the heart.
// Only when it has you, the picture tears; earlier that would look like a stuttering game.

// With LIGHT (Speed.cs) for weak graphics cards: the colours, the dark corners and the fear stay; without what needs a blurred copy of the picture
#ifdef LIGHT
uniform sampler2D screen : hint_screen_texture, repeat_disable, filter_linear;
#else
uniform sampler2D screen : hint_screen_texture, repeat_disable, filter_linear_mipmap;
#endif
uniform float film = 1.0;       // 0..1: how much of the film look
uniform vec2 sweep = vec2(0.0); // how far the picture moved while the shutter was open, in screens
uniform float amount = 0.0;     // fear
uniform float chill = 0.0;      // how close the ghost is
uniform float pulse = 0.0;      // the heart
uniform vec2 pixels = vec2(1920.0, 1080.0); // of the picture
uniform float gamma = 1.0;      // > 1: the dark parts become brighter, the bright ones hardly

#ifdef LIGHT
const int SAMPLES = 4;
#else
const int SAMPLES = 8;
#endif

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

// What a photographer would have made of it
vec3 developed(vec3 color, vec2 uv, vec2 place, float far, float moment) {
	vec2 pixel = 1.0 / pixels, page = vec2(place.x * pixel.y / pixel.x, place.y);
#ifndef LIGHT
	// An old lens: sharp in the middle, soft towards the corners
	vec3 around = blurred(uv, 1.6, pixel);
	color = max(mix(color + (color - around) * 0.35 * (1.0 - far), around, smoothstep(0.35, 1.1, far) * 0.8), vec3(0.0));
	// Depth in the middle tones: what is darker than its surroundings gets darker still
	vec3 wide = blurred(uv, 4.6, pixel);
	float here = dot(color, vec3(0.2126, 0.7152, 0.0722)), there = dot(wide, vec3(0.2126, 0.7152, 0.0722));
	color *= clamp(1.0 + 0.55 * (here - there) / (there + 0.12), 0.72, 1.35);

	// Bright light does not stay where it is: a warm halo in the film, a red one further out, a streak across the glass, and the smears of a thumb on it
	vec3 close = blurred(uv, 3.4, pixel), wider = blurred(uv, 5.6, pixel);
	vec3 halo = vec3(0.34, 0.17, 0.07) * max(max(close.r, close.g) - 0.5, 0.0) + vec3(0.42, 0.13, 0.045) * max(max(wider.r, wider.g) - 0.4, 0.0) + wider * 0.02;
	vec3 streak = vec3(0.0);
	for (int i = 1; i <= 5; i++) {
		float off = float(i) * float(i) * 0.011, weight = exp(-0.42 * float(i));
		streak += weight * (max(textureLod(screen, uv + vec2(off, 0.0), 4.0).rgb - 0.62, 0.0) + max(textureLod(screen, uv - vec2(off, 0.0), 4.0).rgb - 0.62, 0.0));
	}
	halo += streak * vec3(0.16, 0.15, 0.20);
	if (max(wider.r, max(wider.g, wider.b)) > 0.25) { // nowhere near a flame there is nothing to smear
		float smear = pow(noise(page * vec2(5.0, 9.0) + 1.8 * noise(page * 4.0)), 2.0) * 0.6 + smoothstep(0.80, 0.95, noise(page * 46.0)) * 0.12;
		halo += smear * max(wider - 0.25, 0.0) * 0.35 * vec3(1.0, 0.86, 0.72);
	}
	color = 1.0 - (1.0 - min(color, vec3(1.0))) * (1.0 - min(halo, vec3(1.0)));
#else
	color *= 1.12; // as bright as with the halo
#endif

	// The copy: less colour in the dark, deep shadows of cold green and blue, skin and fire of amber, a soft shoulder
	float light = dot(color, vec3(0.2126, 0.7152, 0.0722));
	color = mix(vec3(light), color, mix(0.60, 0.86, smoothstep(0.01, 0.25, light)));
	color *= mix(vec3(0.76, 1.0, 1.18), mix(vec3(1.0, 1.0, 0.95), vec3(1.03, 1.0, 0.94), smoothstep(0.5, 0.95, light)), smoothstep(0.015, 0.30, light));
	color = mix(color, color * color * (3.0 - 2.0 * color), 0.62) * 1.08;
	color = mix(color, 0.62 + 0.36 * (1.0 - exp(-(color - 0.62) / 0.36)), step(0.62, color)); // the shoulder
	color += vec3(0.0025, 0.0065, 0.0125) * (1.0 - light);     // the base of the film is never quite black
	color *= 1.0 + 0.018 * (hash(vec2(moment, 5.0)) - 0.5);    // the lamp of the projector
	// Now and then a speck of dust or a hair on one picture
	if (hash(vec2(floor(moment / 2.0), 9.0)) > 0.86) {
		vec2 speck = page - vec2(hash(vec2(floor(moment / 2.0), 11.0)) * 1.7, hash(vec2(floor(moment / 2.0), 12.0)));
		speck.x += 0.012 * sin(speck.y * 90.0);
		color += 0.10 * smoothstep(0.0011, 0.0004, abs(speck.x)) * smoothstep(0.022, 0.012, abs(speck.y));
	}
	return color;
}

void fragment() {
	float moment = floor(mod(TIME, 60.0) * 24.0);
	vec2 uv = SCREEN_UV + film * (vec2(noise(vec2(TIME * 1.7, 3.0)), noise(vec2(TIME * 1.3, 8.0))) - 0.5) * 0.0012; // the film does not run quite straight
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

	if (film > 0.0) {
		color = mix(color, developed(color, uv, SCREEN_UV, far, moment), film);
	}
	color = mix(color, mix(vec3(dot(color, vec3(0.2126, 0.7152, 0.0722))), color, 0.45) * vec3(0.68, 0.78, 0.9), chill * 0.8);

	// Grain: soft clumps of silver, strongest in the middle tones, a little of it in colour
	float light = dot(color, vec3(0.2126, 0.7152, 0.0722)), tones = 0.35 + 2.2 * sqrt(clamp(light, 0.0, 1.0)) * (1.0 - clamp(light, 0.0, 1.0));
	vec2 speck = FRAGCOORD.xy / 1.7 + vec2(hash(vec2(moment, 1.0)), hash(vec2(moment, 2.0))) * 311.0;
#ifdef LIGHT
	color += film * tones * (noise(speck) - 0.5) * 0.07;
#else
	float silver = noise(speck) + 0.6 * noise(speck * 2.1 + 40.0) - 0.8;
	color += film * tones * (silver * vec3(0.050, 0.046, 0.052) + (vec3(noise(speck * 1.3 + 90.0), noise(speck * 1.3 + 170.0), noise(speck * 1.3 + 250.0)) - 0.5) * 0.014);
#endif
	color += (hash(floor(FRAGCOORD.xy / 2.0) + moment) - 0.5) * 0.09 * amount;
	// Darker towards the corners, the blue last: they sink into the night instead of into grey
	color *= mix(vec3(1.0), vec3(0.36, 0.41, 0.50), film * smoothstep(0.10, 1.12, far * (0.94 + 0.12 * noise(SCREEN_UV * 3.0))));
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
