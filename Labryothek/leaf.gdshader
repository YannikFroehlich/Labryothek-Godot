shader_type spatial;
render_mode cull_disabled;
// A leaf of ivy with five points and pale veins.

varying float own;

void vertex() {
	own = INSTANCE_CUSTOM.r;
	VERTEX.z += 0.15 * (UV.x - 0.5) * (UV.x - 0.5) - 0.12 * UV.y;
}

void fragment() {
	vec2 p = vec2((UV.x - 0.5) * 2.0, (1.0 - UV.y) * 2.0 - 0.75);
	float way = atan(p.x, p.y), far = length(p);
	float edge = 0.62 + 0.3 * pow(abs(cos(way * 2.5)), 1.5) * (1.0 - 0.25 * abs(way) / 3.14159);
	edge *= 1.0 - 0.75 * smoothstep(2.5, 3.14159, abs(way)); // where the stalk is
	if (far > edge) {
		discard;
	}
	float vein = smoothstep(0.07, 0.0, abs(sin(way * 2.5)) * far) * 0.6;
	vec3 color = mix(vec3(0.012, 0.045, 0.01), vec3(0.05, 0.1, 0.018), own);
	color = mix(color, vec3(0.11, 0.06, 0.015), step(0.93, own)); // some are dry
	ALBEDO = mix(color, color * 2.2 + 0.01, vein) * (0.7 + 0.4 * far);
	ROUGHNESS = 0.5;
	SPECULAR = 0.3;
	NORMAL = normalize(NORMAL + vec3(p * 0.35, 0.0));
}
