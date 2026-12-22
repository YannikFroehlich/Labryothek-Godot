shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, shadows_disabled, cull_disabled;
// A glowing letter rising from the book, always turned to the viewer.
#include "res://rune.gdshaderinc"

varying flat float seed;

void vertex() {
	seed = float(INSTANCE_ID);
	float size = length(MODEL_MATRIX[0].xyz);
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0] * size, INV_VIEW_MATRIX[1] * size, INV_VIEW_MATRIX[2] * size, MODEL_MATRIX[3]);
}

void fragment() {
	float halo = 0.25 * pow(max(0.0, 1.0 - 2.0 * length(UV - 0.5)), 2.0);
	ALBEDO = vec3(1.0, 0.36, 0.03) * 0.9;
	ALPHA = (rune(vec2(UV.x, 1.0 - UV.y), seed) + halo) * COLOR.a;
}
