shader_type canvas_item;
// The round minimap: one pixel of "map" is one cell. Alpha 0 = nothing there, 0.5 = wall, 1 = a cell with grid lines.

uniform sampler2D map : filter_linear, repeat_disable;
uniform float fine = 1.0;    // pixels per cell; more than one: free shapes, without grid lines
uniform vec2 centre;         // where the player stands, in cells
uniform float radius = 7.5;  // cells from the centre to the rim
uniform vec3 map_ground;     // the colours come from Interface/interface.json
uniform vec3 map_edge;
uniform vec3 map_wall;
uniform vec3 map_rim;
uniform float pixels = 1.0;  // how large they are drawn, of the 220 it is wide

void fragment() {
	vec2 p = UV * 2.0 - 1.0, wide = fwidth(p);
	if (pixels > 1.0)
		p = (floor(UV * 220.0 / pixels) + 0.5) * pixels / 110.0 - 1.0;
	float r = length(p), soft = 0.7 * (wide.x + wide.y);
	vec2 at = centre + p * radius;
	vec3 color = map_ground;
	if (fine > 1.0) {
		vec2 uv = at * fine / vec2(textureSize(map, 0));
		if (all(greaterThanEqual(uv, vec2(0.0))) && all(lessThan(uv, vec2(1.0))))
{
			vec4 here = texture(map, uv);
			// Alpha: how far the wall is away. Its edge stays sharp however large the map is drawn
			float away = (here.a - 0.5) * 2.0, thin = (wide.x + wide.y) * radius;
			color = mix(here.rgb, map_rim, smoothstep(-0.06 - thin, -0.06, away));
			color = mix(color, map_wall, smoothstep(-0.5 * thin, 0.5 * thin, away));
		}
	} else if (all(greaterThanEqual(at, vec2(0.0))) && all(lessThan(at, vec2(textureSize(map, 0))))) {
		vec4 cell = texelFetch(map, ivec2(at), 0);
		vec2 edge = min(fract(at), 1.0 - fract(at));
		float line = cell.a > 0.75 ? 1.0 - smoothstep(0.03, 0.03 + 1.5 * wide.x * radius, min(edge.x, edge.y)) : 0.0;
		color = cell.a > 0.0 ? mix(cell.rgb, 0.87 * map_edge, line) : map_ground;
	}
	color = mix(color, map_ground, 0.95 * smoothstep(0.72, 0.99, r));
	color = mix(color, map_edge, smoothstep(0.95 - soft, 0.95, r)); // the rim
	COLOR = vec4(color, 1.0 - smoothstep(1.0 - soft, 1.0, r));
}
