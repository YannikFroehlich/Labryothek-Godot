shader_type spatial;
// Dead skin: dry where it is pale, wet where ink soaked it. With every beat of the heart something runs through the veins.

uniform vec4 tint : source_color = vec4(1.0);
uniform sampler2D bright : filter_linear_mipmap_anisotropic;
uniform sampler2D rough : filter_linear_mipmap;
uniform sampler2D bumps : hint_normal, filter_linear_mipmap_anisotropic;
uniform sampler2D veins : filter_linear_mipmap_anisotropic;
uniform float pulse = 0.0; // 0..1 through a beat
uniform float rage = 0.0;

float beat(float at) { return exp(-7.0 * fract(at)) + 0.6 * exp(-9.0 * fract(at - 0.24)); }

void fragment() {
	float vein = texture(veins, UV * 0.8).r;
	vec3 skin = COLOR.rgb * tint.rgb * texture(bright, UV).r;
	float ink = 1.0 - smoothstep(0.004, 0.05, dot(skin, vec3(0.3, 0.5, 0.2)));
	ALBEDO = mix(skin, vec3(0.012, 0.008, 0.012), vein * 0.75);
	ROUGHNESS = mix(texture(rough, UV).g * 0.8, 0.22, ink);
	SPECULAR = mix(0.35, 0.7, ink);
	NORMAL_MAP = texture(bumps, UV).rgb;
	NORMAL_MAP_DEPTH = mix(1.1, 0.5, ink);
	RIM = 0.25;
	RIM_TINT = 0.4;
	float far = COLOR.a; // from the heart
	float lit = (0.12 + beat(pulse - far * 0.55)) * mix(0.10 * exp(-far * 9.0), exp(-far * 1.3), clamp(rage, 0.0, 1.0));
	EMISSION = vec3(1.0, 0.13, 0.015) * vein * lit * (0.6 + 1.6 * rage);
}
