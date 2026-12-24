shader_type spatial;
render_mode unshaded, shadows_disabled, fog_disabled;
// Old glass in lead, and the night outside.

instance uniform float own = 0.0;

#include "outside.gdshaderinc"

void fragment() {
	vec2 p = vec2((UV.x - 0.5) * 0.38, (0.5 - UV.y)); // cells, from the middle
	// Two arcs that meet at the top
	float arch = length(vec2(abs(p.x) + 0.19, max(p.y - 0.17, 0.0))) - 0.38;
	vec2 slant = vec2(p.x + p.y * 0.6, p.x - p.y * 0.6) * 5.7 + 0.5;
	vec2 pane = floor(slant), from_lead = 0.5 - abs(fract(slant) - 0.5);
	float lead = min(from_lead.x, from_lead.y), soft = fwidth(slant.x) + 0.004;

	// The way one looks, seen from the wall: right, up, out
	mat3 wall = mat3(normalize(MODEL_MATRIX[0].xyz), normalize(MODEL_MATRIX[1].xyz), -normalize(MODEL_MATRIX[2].xyz));
	vec3 way = normalize(-(INV_VIEW_MATRIX * vec4(VIEW, 0.0)).xyz * wall), eye = CAMERA_POSITION_WORLD * wall;
	float pixel = max(length(fwidth(way)), 0.0004);
	float side = floor(dot(wall[2], vec3(1.0, 0.0, 2.0)) + 2.5);
	// Every pane sits a little crooked, and old glass has waves
	way.xy += (vec2(hash(pane + own * 9.0), hash(pane + 7.0)) - 0.5) * 0.018 + (vec2(noise(p * 26.0 + own * 9.0), noise(p * 26.0 + 40.0)) - 0.5) * 0.012;
	vec3 color = outside(eye, way, side, pixel);
	// Glass: slightly green, dirty towards the lead, and a breath of the room in it when seen from the side
	color *= mix(vec3(0.82, 0.93, 0.9), vec3(1.0), hash(pane + own * 3.0)) * (0.7 + 0.3 * smoothstep(0.0, 0.16, lead));
	color += vec3(0.05, 0.03, 0.015) * pow(1.0 - clamp(way.z, 0.0, 1.0), 3.0) * (0.5 + hash(pane + 2.0));
	color = mix(color, vec3(0.006) + vec3(0.03, 0.035, 0.045) * smoothstep(0.018, 0.0, lead), 1.0 - smoothstep(0.022, 0.022 + soft, lead));
	ALBEDO = mix(color, vec3(0.012, 0.012, 0.014), smoothstep(-0.004, 0.004, arch));
}
