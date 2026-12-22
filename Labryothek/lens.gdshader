shader_type canvas_item;
// Over the whole picture, as if a camera had filmed it: it smears a little while the view turns, has grain, darker corners
// and the colours of film. While the ghost has its eye on you it narrows, the colours come apart, more grain crawls over it.
// Only when it has you, the picture tears; earlier that would look like a stuttering game.

uniform sampler2D screen : hint_screen_texture, repeat_disable, filter_linear;
uniform float film = 1.0;       // 0..1: how much of the film look
uniform vec2 sweep = vec2(0.0); // how far the picture moved while the shutter was open, in screens
uniform float amount = 0.0;     // fear
uniform float gamma = 1.0;      // > 1: the dark parts become brighter, the bright ones hardly

const int SAMPLES = 8;

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453);
}

vec3 seen(vec2 uv, vec2 apart) {
	return vec3(texture(screen, uv + apart).r, texture(screen, uv).g, texture(screen, uv - apart).b);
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

	// Film: colours less loud, a soft curve, cool shadows and warm lights
	float light = dot(color, vec3(0.2126, 0.7152, 0.0722));
	vec3 graded = mix(vec3(light), color, 0.8);
	graded = mix(graded, graded * graded * (3.0 - 2.0 * graded), 0.2) * 1.08;
	graded *= mix(vec3(0.9, 1.0, 1.1), vec3(1.04, 1.0, 0.94), smoothstep(0.0, 0.5, light));
	color = mix(color, graded, film);

	color += (hash(floor(FRAGCOORD.xy / 1.5) + moment) - 0.5) * 0.055 * film * (1.0 - 0.7 * light);
	color += (hash(floor(FRAGCOORD.xy / 2.0) + moment) - 0.5) * 0.09 * amount;
	color *= 1.0 - 0.28 * film * smoothstep(0.15, 1.0, far);
	color *= 1.0 - amount * smoothstep(0.3, 0.85, length(out_there));
	COLOR = vec4(pow(max(color, vec3(0.0)), vec3(1.0 / gamma)), 1.0);
}
