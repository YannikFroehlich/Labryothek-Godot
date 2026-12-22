shader_type spatial;
// Rolled-up parchment: yellowed, with a ribbon round its middle and the layers to be seen at the ends.

varying float own;
varying vec3 at;

void vertex() {
	own = INSTANCE_CUSTOM.r;
	at = VERTEX;
}

void fragment() {
	vec3 color = mix(vec3(0.42, 0.3, 0.15), vec3(0.62, 0.5, 0.31), fract(own * 7.3));
	float far = length(at.xz) * 2.0;
	if (abs(at.y) > 0.499) {
		float turn = atan(at.z, at.x) / 6.28318;
		color *= mix(0.12, 1.0, smoothstep(0.22, 0.3, far)) * (0.6 + 0.4 * smoothstep(0.2, 0.6, abs(fract(far * 4.0 + turn) - 0.5) * 2.0));
	} else {
		color *= 0.8 + 0.2 * sin(at.y * 90.0 + own * 60.0) * sin(at.y * 37.0);
		if (own > 0.45 && abs(at.y) < 0.045) {
			color = own > 0.8 ? vec3(0.03, 0.05, 0.12) : vec3(0.2, 0.012, 0.015);
		}
	}
	ALBEDO = color;
	ROUGHNESS = 0.9;
	SPECULAR = 0.1;
}
