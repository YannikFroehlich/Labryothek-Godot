shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, shadows_disabled, cull_back;
// Light falling on the book from above.

uniform float power = 1.0;

void fragment() {
	float edge = pow(clamp(dot(NORMAL, VIEW), 0.0, 1.0), 2.5); // soft sides
	ALBEDO = vec3(1.0, 0.55, 0.18);
	ALPHA = clamp(edge * 0.13 * power * smoothstep(0.0, 0.35, 1.0 - UV.y * 2.0) * (0.9 + 0.1 * sin(TIME * 2.3)), 0.0, 1.0);
}
