shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, shadows_disabled, cull_disabled;
// A candle flame: upright, turned to the viewer, never quite still.

instance uniform float power = 1.0; // goes down when it nearly goes out
varying float own;

void vertex() {
	own = MODEL_MATRIX[3].x * 7.3 + MODEL_MATRIX[3].z * 3.1;
	VERTEX *= vec3(0.5 + 0.5 * power, power, 1.0);
	vec3 right = normalize(vec3(INV_VIEW_MATRIX[0].x, 0.0, INV_VIEW_MATRIX[0].z));
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(vec4(right, 0.0), vec4(0.0, 1.0, 0.0, 0.0), vec4(cross(right, vec3(0.0, 1.0, 0.0)), 0.0), MODEL_MATRIX[3]);
}

void fragment() {
	float y = 1.0 - UV.y;
	float sway = (sin(TIME * 2.1 + own) + 0.5 * sin(TIME * 4.7 + own * 2.0)) * 0.06 * y * y;
	float x = abs(UV.x - 0.5 - sway) * 2.0;
	float high = 0.88 + 0.07 * sin(TIME * 3.1 + own * 3.0);
	float half_width = 0.62 * sqrt(clamp(y * 6.0, 0.0, 1.0)) * pow(clamp(1.0 - y / high, 0.0, 1.0), 0.7);
	float flame = 1.0 - smoothstep(half_width * 0.5, half_width + 0.02, x);
	flame *= step(0.001, half_width);
	ALBEDO = mix(vec3(1.0, 0.25, 0.02), vec3(1.0, 0.55, 0.14), flame * (1.0 - y)) * 1.3;
	ALPHA = flame * smoothstep(0.0, 0.15, y);
}
