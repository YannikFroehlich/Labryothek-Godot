shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, shadows_disabled, cull_disabled;
// The fire of the torch: upright, turned to the viewer, torn by noise that rushes upwards.

uniform float power = 1.0; // goes down with the light
uniform float lean = 0.0;  // blown aside when the torch moves

void vertex() {
	vec3 right = normalize(vec3(INV_VIEW_MATRIX[0].x, 0.0, INV_VIEW_MATRIX[0].z));
	VERTEX.y *= mix(0.35, 1.0, power);
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(vec4(right, 0.0), vec4(0.0, 1.0, 0.0, 0.0), vec4(cross(right, vec3(0.0, 1.0, 0.0)), 0.0), MODEL_MATRIX[3]);
}

float hash(vec2 p) {
	vec3 q = fract(vec3(p.xyx) * 0.1031);
	q += dot(q, q.yzx + 33.33);
	return fract((q.x + q.y) * q.z);
}

float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

void fragment() {
	float t = mod(TIME, 200.0), y = 1.0 - UV.y, x = (UV.x - 0.5) * 2.0 - lean * y * y;
	float slow = noise(vec2(x * 1.6, y * 2.4 - t * 2.6)) - 0.5, quick = noise(vec2(x * 5.0 + 7.0, y * 5.0 - t * 5.5)) - 0.5;
	x += slow * 1.1 * y + quick * 0.25 * y;
	float wide = 0.62 * sqrt(clamp(y * 4.0, 0.0, 1.0)) * pow(clamp(1.0 - y, 0.0, 1.0), 0.75) + 0.001;
	float heat = (1.0 - smoothstep(0.1, 1.0, abs(x) / wide)) * (1.35 - y) + quick * 0.7 * y;
	heat = clamp(heat * smoothstep(0.0, 0.14, y) * (1.0 - smoothstep(0.75, 1.0, y)), 0.0, 1.0);
	ALBEDO = mix(vec3(0.7, 0.05, 0.0), mix(vec3(1.0, 0.27, 0.02), vec3(1.0, 0.55, 0.13), smoothstep(0.5, 1.0, heat)), smoothstep(0.05, 0.6, heat)) * 1.7;
	ALPHA = smoothstep(0.08, 0.5, heat) * mix(0.5, 1.0, power) * smoothstep(0.0, 0.03, power);
}
