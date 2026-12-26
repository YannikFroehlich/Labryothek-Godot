shader_type spatial;
render_mode unshaded, blend_premul_alpha, depth_draw_never, depth_test_disabled, shadows_disabled, cull_front, fog_disabled;
// Its far sides are drawn, so it is still there when the eyes are inside the box; what stands before it is asked for instead.
// A fire that stands upright in a box, however the box is turned. The box is 1 high for a full fire and only says where to look for it.

#include "fire.gdshaderinc"

instance uniform float power = 1.0; // goes down with the light
instance uniform float own = 0.0;
uniform sampler2D depth : hint_depth_texture, repeat_disable, filter_nearest;
#if CURRENT_RENDERER == RENDERER_COMPATIBILITY // OpenGL, for very old PCs, counts from -1
#define DEPTH_OF(z) ((z) * 2.0 - 1.0)
#else
#define DEPTH_OF(z) (z)
#endif
uniform vec3 trail[5];              // blown aside, in heights of the fire
varying vec3 at;
varying flat float size;

void vertex() {
	VERTEX.y += 0.5; // from its foot up
	at = VERTEX;
	size = length(MODEL_MATRIX[1].xyz);
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(vec4(size, 0.0, 0.0, 0.0), vec4(0.0, size, 0.0, 0.0), vec4(0.0, 0.0, size, 0.0), MODEL_MATRIX[3]);
}

void fragment() {
	vec3 eye = (CAMERA_POSITION_WORLD - NODE_POSITION_WORLD) / size;
	float low = mix(0.3, 1.0, smoothstep(0.0, 1.0, power)), slim = mix(0.55, 1.0, smoothstep(0.0, 0.7, power));
	vec3 grown = vec3(slim, low, slim);
	vec4 solid = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, DEPTH_OF(texture(depth, SCREEN_UV).x), 1.0);
	vec3 before = eye + (at - eye) * (solid.z / solid.w) / VERTEX.z; // the solid thing behind or in front of it
	vec4 fire = fire_seen(eye / grown, normalize((at - eye) / grown), length((before - eye) / grown), mod(TIME, 600.0) * 0.55, own, trail);
	fire *= smoothstep(0.0, 0.06, power);
	// Bright, but it keeps its colour
	ALBEDO = fire.rgb * mix(0.8, 1.35, clamp(power, 0.0, 1.0)) / (1.0 + 0.6 * max(fire.r, fire.g));
	ALBEDO *= vec3(1.0, 0.88, 0.72);
	ALPHA = fire.a;
}
