shader_type spatial;
render_mode unshaded, depth_draw_never, shadows_disabled;
// One golden arrow of the hint path on the floor. The light runs along the way, towards the goal.

varying float place; // cells from the start of the path

void vertex() {
	place = INSTANCE_CUSTOM.x;
}

void fragment() {
	float x = abs(UV.x - 0.5);
	float from_line = abs(UV.y - 0.25 - x); // the arrow head: two strokes that meet in front
	float shape = (1.0 - smoothstep(0.07, 0.13, from_line)) * (1.0 - smoothstep(0.36, 0.44, x));
	float pulse = pow(0.5 + 0.5 * sin(place * 1.6 - TIME * 5.0), 3.0);
	ALBEDO = vec3(1.0, 0.42, 0.04) * (0.45 + 0.6 * pulse);
	ALPHA = shape * (0.35 + 0.55 * pulse);
}
