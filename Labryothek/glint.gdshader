shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, shadows_disabled, cull_disabled, fog_disabled;
// Something small of metal catches the light: a star that twinkles now and then. Turned to the viewer.

instance uniform float own = 0.0;
instance uniform vec3 tint : source_color = vec3(1.0, 0.87, 0.62);

void vertex() {
	VERTEX *= length(MODEL_MATRIX[0].xyz);
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0], INV_VIEW_MATRIX[1], INV_VIEW_MATRIX[2], MODEL_MATRIX[3]);
	MODELVIEW_MATRIX[3].z += 0.16; // before the board and the books beside it
}

void fragment() {
	vec2 p = abs(UV - 0.5) * 2.0;
	float t = mod(TIME, 600.0) + own;
	float twinkle = 0.35 + 0.65 * pow(0.5 + 0.5 * sin(t * 1.9), 6.0);
	float star = max(0.0, 1.0 - length(p)) * (0.012 / (p.x * p.y + 0.012)) * 0.7 + 0.8 * exp(-dot(p, p) * 40.0);
	ALBEDO = tint * star * twinkle * max(0.0, 1.0 - length(p));
}
