shader_type canvas_item;
// While a maze is made: a book by candlelight, in which a labyrinth is drawn from its middle outwards.
// The pictures are rendered by Sculpting/loading.py.

#include "fire.gdshaderinc"

uniform sampler2D candle1 : filter_linear_mipmap, repeat_disable; // the candle leans to the left
uniform sampler2D candle2 : filter_linear_mipmap, repeat_disable; // and to the right
uniform sampler2D moon : filter_linear_mipmap, repeat_disable;
uniform sampler2D ink : filter_linear, repeat_disable;  // red: when, green: how much
const vec2 wick = vec2(0.7894, 0.4026); // as loading.py prints it
uniform vec2 size = vec2(1600.0, 900.0);
uniform float done = 0.0;
uniform float age = 0.0;
uniform float gone = 0.0; // 1 = one sees through it

vec3 light_of(sampler2D picture, vec2 uv) {
	return pow(texture(picture, uv).rgb, vec3(2.2));
}

void fragment() {
	// As large as the screen, whatever its shape; one comes slowly closer
	const float wide = 16.0 / 9.0;
	float shape = size.x / size.y, near = 1.0 / (1.03 + 0.012 * age / (1.0 + 0.05 * age));
	vec2 uv = (UV - 0.5) * near * (shape > wide ? vec2(1.0, wide / shape) : vec2(shape / wide, 1.0)) + 0.5;
	uv += 0.0012 * vec2(sin(age * 0.5), cos(age * 0.37));

	float sway = fire_noise(vec3(age * 1.7, 3.0, 1.0)) * 0.7 + fire_noise(vec3(age * 5.0, 8.0, 1.0)) * 0.3;
	float flicker = 0.78 + 0.3 * fire_noise(vec3(age * 2.6, 1.0, 5.0)) + 0.12 * fire_noise(vec3(age * 9.0, 2.0, 5.0));
	vec3 color = mix(light_of(candle1, uv), light_of(candle2, uv), smoothstep(0.2, 0.8, sway)) * flicker;
	color += light_of(moon, uv) * (0.34 + 0.12 * fire_noise(vec3(age * 0.25, 4.0, 2.0)));

	// The ink runs outwards, wet and glowing where it is just being drawn
	vec4 line = texture(ink, uv);
	float front = done * 1.12 - 0.06 - line.r + 0.05 * (fire_noise(vec3(uv * 70.0, 0.0)) - 0.5);
	float drawn = smoothstep(0.0, 0.03, front) * line.g, wet = exp(-max(front, 0.0) * 9.0) * step(0.0, front);
	color *= 1.0 - 0.9 * drawn;
	color += vec3(1.0, 0.46, 0.1) * drawn * wet * 2.6;
	vec2 texel = 1.0 / vec2(textureSize(ink, 0));
	float round_it = 0.0;
	for (int i = 0; i < 12; i++) {
		float a = float(i) * 2.4;
		round_it += texture(ink, uv + vec2(cos(a), sin(a)) * texel * (2.0 + float(i))).g;
	}
	color += vec3(1.0, 0.36, 0.06) * round_it / 12.0 * wet * 0.9;

	// The flame
	vec2 p = (uv - wick) * vec2(wide, -1.0) / 0.115; // it is 1 high
	p.x -= (sway - 0.5) * 0.3 * p.y * p.y + 0.03 * sin(age * 11.0 - p.y * 5.0) * p.y;
	float tall = 0.86 + 0.16 * flicker, y = p.y / tall;
	float half_wide = 0.17 * pow(clamp(y + 0.03, 0.0, 1.0), 0.5) * pow(clamp(1.0 - y, 0.0, 1.0), 0.75) * 1.75;
	float body = y > -0.03 && y < 1.0 ? 1.0 - smoothstep(0.35, 1.0, abs(p.x) / max(half_wide, 0.001)) : 0.0;
	vec3 fire = mix(vec3(1.0, 0.42, 0.07), vec3(1.0, 0.78, 0.38), smoothstep(0.1, 0.9, body)) * (0.55 + 1.5 * smoothstep(0.05, 0.5, y));
	fire = mix(vec3(0.05, 0.12, 0.5), fire, smoothstep(0.0, 0.22, y + 0.12 * body));
	color = mix(color, fire * 1.5, body * smoothstep(-0.03, 0.12, y));
	float away = length(p - vec2(0.0, 0.42));
	color += vec3(1.0, 0.45, 0.13) * flicker * (0.17 * exp(-away * 1.5) + 0.035 * exp(-away * 0.35));

	// Dust in its light
	for (int i = 0; i < 3; i++) {
		float far = 9.0 + 5.0 * float(i);
		vec2 q = (uv + vec2(0.006 * sin(age * 0.3 + float(i)), 0.012 * age / (1.0 + float(i)))) * vec2(wide, 1.0) * far;
		vec2 cell = floor(q);
		vec3 h = vec3(fire_hash(vec3(cell, float(i))), fire_hash(vec3(cell, float(i) + 7.0)), fire_hash(vec3(cell, float(i) + 13.0)));
		float speck = smoothstep(0.035, 0.0, length(fract(q) - 0.2 - 0.6 * h.xy)) * step(0.72, h.z) * (0.5 + 0.5 * sin(age * (0.6 + h.x) + 6.0 * h.y));
		color += vec3(1.0, 0.55, 0.2) * speck * 0.5 * exp(-away * 0.22);
	}

	float edge = length((UV - 0.5) * vec2(1.0, 0.9));
	color *= 1.0 - 0.75 * smoothstep(0.38, 0.8, edge);
	color *= 1.0 - 0.6 * smoothstep(0.84, 0.97, UV.y); // for the text
	color *= smoothstep(0.0, 0.35, age); // out of the dark
	color = color * 1.25 / (1.0 + 0.35 * color);
	color += (fire_hash(vec3(FRAGCOORD.xy, floor(age * 24.0))) - 0.5) * 0.008;
	COLOR = vec4(pow(max(color, 0.0), vec3(1.0 / 2.2)), 1.0 - gone);
}
