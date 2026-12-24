shader_type spatial;
render_mode unshaded, shadows_disabled, fog_disabled;
// The night behind a window without glass.

#include "outside.gdshaderinc"

void fragment() {
	// The way one looks, seen from the wall: right, up, out
	mat3 wall = mat3(normalize(MODEL_MATRIX[0].xyz), normalize(MODEL_MATRIX[1].xyz), -normalize(MODEL_MATRIX[2].xyz));
	vec3 way = normalize(-(INV_VIEW_MATRIX * vec4(VIEW, 0.0)).xyz * wall), eye = CAMERA_POSITION_WORLD * wall;
	float pixel = max(length(fwidth(way)), 0.0004);
	float side = floor(dot(wall[2], vec3(1.0, 0.0, 2.0)) + 2.5);
	ALBEDO = outside(eye, way, side, pixel);
}
