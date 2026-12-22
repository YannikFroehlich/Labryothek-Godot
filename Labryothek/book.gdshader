shader_type spatial;
// A book cover: leather in the colour of the instance, gilded bands and sometimes a title plate on the spine.
// UV.x runs across the spine (negative: not the spine), UV.y from the bottom to the top.

varying flat vec3 style;

void vertex() {
	style = INSTANCE_CUSTOM.rgb;
}

float band(float y, float at, float width) {
	float pixel = fwidth(y); // far away a band is thinner than a pixel: fade it instead of letting it flicker
	return (1.0 - smoothstep(width - pixel * 0.5, width + pixel * 0.5, abs(y - at))) * min(1.0, 2.0 * width / pixel);
}

void fragment() {
	float y = UV.y;
	float edge = 0.08 + 0.1 * style.x; // distance of the bands from both ends
	float gold = band(y, edge, 0.008) + band(y, 1.0 - edge, 0.008);
	if (style.y > 0.45) { // raised double bands
		gold += band(y, edge + 0.035, 0.004) + band(y, 1.0 - edge - 0.035, 0.004);
	}
	float plate = style.z > 0.4 ? band(y, 0.68, 0.055) * step(abs(UV.x - 0.5), 0.36) : 0.0;
	gold += plate * (step(0.045, abs(y - 0.68)) + band(y, 0.69, 0.006) + band(y, 0.665, 0.005));
	gold = UV.x < 0.0 ? 0.0 : clamp(gold, 0.0, 1.0) * step(0.15, style.x + style.y); // some books are plain
	plate = UV.x < 0.0 ? 0.0 : plate;

	float wear = 0.82 + 0.18 * smoothstep(0.0, 0.12, y) * smoothstep(1.0, 0.94, y);
	vec3 leather = mix(COLOR.rgb * wear, COLOR.rgb * 0.25, plate);
	ALBEDO = mix(leather, vec3(0.72, 0.46, 0.13), gold);
	METALLIC = gold * 0.75;
	ROUGHNESS = mix(0.6, 0.35, gold);
	SPECULAR = 0.4;
}
