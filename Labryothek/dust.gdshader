shader_type spatial;
render_mode blend_add, depth_draw_never, cull_disabled, shadows_disabled, specular_disabled, ambient_light_disabled, fog_disabled;
// Dust that hangs in the air round the player. It is lit by the real lights, so it glows round the torch and glitters in the moonlight.
// Every speck stays where it is in the maze; one that is left behind turns up again on the other side.

uniform float room = 4.0; // edge of the cube they fill
uniform float size = 0.0045;
varying float seen;

void vertex() {
	vec3 own = INSTANCE_CUSTOM.xyz;
	float t = TIME * (0.4 + 0.6 * INSTANCE_CUSTOM.w);
	vec3 drift = vec3(sin(t * 0.31 + own.y * 40.0), sin(t * 0.23 + own.z * 40.0) * 0.7, cos(t * 0.27 + own.x * 40.0)) * 0.22 + vec3(0.03, -0.018, 0.02) * t;
	vec3 at = mod(own * room + drift - CAMERA_POSITION_WORLD, room) - room * 0.5; // from the camera
	float far = length(at);
	seen = smoothstep(0.25, 0.6, far) * (1.0 - smoothstep(room * 0.36, room * 0.5, far)) * (0.35 + 0.65 * abs(sin(t * 0.9 + own.x * 60.0))); // turns and glints
	vec3 corner = (INV_VIEW_MATRIX[0].xyz * VERTEX.x + INV_VIEW_MATRIX[1].xyz * VERTEX.y) * size * (0.5 + INSTANCE_CUSTOM.w);
	MODELVIEW_MATRIX = VIEW_MATRIX;
	VERTEX = CAMERA_POSITION_WORLD + at + corner;
	NORMAL = INV_VIEW_MATRIX[2].xyz;
}

void fragment() {
	ALBEDO = vec3(1.0, 0.93, 0.82);
	ALPHA = seen * smoothstep(0.5, 0.1, length(UV - 0.5));
}

void light() {
	DIFFUSE_LIGHT += min(ATTENUATION * LIGHT_COLOR, vec3(2.0)) * 0.3; // from every side the same
}
