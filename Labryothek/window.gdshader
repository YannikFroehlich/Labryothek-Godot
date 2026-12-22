shader_type spatial;
render_mode unshaded, shadows_disabled;
// Old glass in lead with the night behind it: the moon, clouds that drift by, and a pointed arch of stone at the top.

instance uniform float own = 0.0;

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float noise(vec2 p) {
	vec2 i = floor(p), f = smoothstep(0.0, 1.0, fract(p));
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

void fragment() {
	vec2 p = vec2((UV.x - 0.5) * 0.38, (0.5 - UV.y)); // cells, from the middle
	// Two arcs that meet at the top
	float arch = length(vec2(abs(p.x) + 0.19, max(p.y - 0.17, 0.0))) - 0.38;
	vec2 lead = abs(fract(vec2(p.x + p.y * 0.6, p.x - p.y * 0.6) * 10.5) - 0.5);
	vec2 pane = floor(vec2(p.x + p.y * 0.6, p.x - p.y * 0.6) * 10.5);
	float bars = smoothstep(0.43, 0.48, max(lead.x, lead.y));
	vec2 bent = p + (vec2(hash(pane + own), hash(pane + 7.0)) - 0.5) * 0.02 + (noise(p * 40.0) - 0.5) * 0.006; // no pane is even
	float clouds = noise(bent * vec2(5.0, 11.0) + vec2(TIME * 0.05 + own * 40.0, 0.0)) * 0.65 + noise(bent * vec2(12.0, 26.0) + vec2(TIME * 0.08, own * 9.0)) * 0.35;
	vec2 moon = bent - vec2(0.05 - 0.1 * own, 0.12);
	float disc = smoothstep(0.075, 0.068, length(moon));
	float halo = exp(-length(moon) * 9.0);
	vec3 color = mix(vec3(0.02, 0.035, 0.09), vec3(0.12, 0.17, 0.3), clouds * (0.4 + halo));
	color += vec3(0.35, 0.48, 0.75) * halo * (0.5 + 0.5 * clouds);
	color = mix(color, vec3(1.3, 1.4, 1.5) * (0.75 + 0.35 * noise(moon * 45.0)), disc * (1.0 - 0.6 * smoothstep(0.55, 0.8, clouds)));
	color *= 0.75 + 0.4 * hash(pane + own * 3.0);
	color = mix(color, vec3(0.004), bars);
	ALBEDO = mix(color, vec3(0.012, 0.012, 0.014), smoothstep(-0.004, 0.004, arch));
}
