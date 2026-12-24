shader_type canvas_item;
// The round minimap: one pixel of "map" is one cell. Alpha 0 = nothing there, 0.5 = wall, 1 = a cell with grid lines.

uniform sampler2D map : filter_linear, repeat_disable;
uniform float fine = 1.0;    // pixels per cell; more than one: free shapes, without grid lines
uniform vec2 centre;         // where the player stands, in cells
uniform float radius = 7.5;  // cells from the centre to the rim

void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	float r = length(p), soft = fwidth(r);
	vec2 at = centre + p * radius;
	vec3 dark = vec3(0.10, 0.07, 0.043), color = dark;
	if (fine > 1.0) {
		vec2 uv = at * fine / vec2(textureSize(map, 0));
		if (all(greaterThanEqual(uv, vec2(0.0))) && all(lessThan(uv, vec2(1.0))))
{
			vec4 here = texture(map, uv);
			// Alpha: how far the wall is away. Its edge stays sharp however large the map is drawn
			float away = (here.a - 0.5) * 2.0, thin = fwidth(at.x) + fwidth(at.y);
			color = mix(here.rgb, vec3(0.42, 0.29, 0.17), smoothstep(-0.06 - thin, -0.06, away));
			color = mix(color, vec3(0.165, 0.114, 0.078), smoothstep(-0.5 * thin, 0.5 * thin, away));
		}
	} else if (all(greaterThanEqual(at, vec2(0.0))) && all(lessThan(at, vec2(textureSize(map, 0))))) {
		vec4 cell = texelFetch(map, ivec2(at), 0);
		vec2 edge = min(fract(at), 1.0 - fract(at));
		float line = cell.a > 0.75 ? 1.0 - smoothstep(0.03, 0.03 + 1.5 * fwidth(at.x), min(edge.x, edge.y)) : 0.0;
		color = cell.a > 0.0 ? mix(cell.rgb, vec3(0.54, 0.45, 0.31), line) : dark;
	}
	color = mix(color, dark, 0.95 * smoothstep(0.72, 0.99, r));
	color = mix(color, vec3(0.62, 0.53, 0.35), smoothstep(0.95 - soft, 0.95, r)); // the rim
	COLOR = vec4(color, 1.0 - smoothstep(1.0 - soft, 1.0, r));
}
