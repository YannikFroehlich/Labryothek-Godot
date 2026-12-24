shader_type canvas_item;
// The golden logo comes up out of the dark: round the labyrinth from its way in, then along the name. At last a light runs over it.

uniform float age = 9.0;

void fragment() {
	vec4 logo = texture(TEXTURE, UV);
	vec2 at = (UV - vec2(0.5, 0.367)) * vec2(1800.0 / 1520.0, 1.0);
	float when = length(at) < 0.12 ? 0.9 : UV.y < 0.68 ? 0.15 + 0.9 * fract(atan(at.x, at.y) / TAU) : 0.85 + 0.6 * UV.x;
	float lit = smoothstep(when, when + 0.4, age);
	float ray = (UV.x + 0.4 * UV.y - 1.5 * (age - 1.8)) * 8.0;
	COLOR = vec4(logo.rgb * (1.0 + 5.0 * lit * (1.0 - lit) + 0.8 * exp(-ray * ray)), logo.a * lit) * COLOR;
}
