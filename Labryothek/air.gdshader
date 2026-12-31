shader_type spatial;
render_mode unshaded, blend_premul_alpha, depth_test_disabled, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled, skip_vertex_transform;
// What the renderer for phones cannot do by itself, for the whole picture at once: corners and gaps are darker (ambient occlusion),
// and the light of the torch hangs in the air, with mist over the floor (volumetric fog). See Mood.cs.

uniform sampler2D depths : hint_depth_texture, repeat_disable, filter_nearest;
uniform sampler3D dice : repeat_enable, filter_linear; // see Dice in Speed.cs
uniform int looks = 8;      // for the corners; 0 = none
uniform int steps = 5;      // through the air; 0 = none
uniform vec3 fire;          // where the torch burns, in the world
uniform vec3 glow : source_color = vec3(1.0, 0.8, 0.55);
uniform float strength = 1.0; // of its light
uniform float ground = 0.0;
uniform float thick = 1.0;

const float REACH = 0.45; // m, how far a corner is dark
const float FAR = 9.0;    // m, the air behind is not worked out

vec3 place(vec2 uv, mat4 back) {
	vec4 at = back * vec4(uv * 2.0 - 1.0, max(textureLod(depths, uv, 0.0).r, 0.00001), 1.0);
	return at.xyz / at.w;
}

// Which way the surface goes, from the neighbour that lies on it, too
vec3 slope(vec3 at, vec3 one, vec3 other) {
	return abs(one.z - at.z) < abs(other.z - at.z) ? one - at : at - other;
}

void vertex() {
	POSITION = vec4(VERTEX.xy * 2.0, 1.0, 1.0);
}

void fragment() {
	vec2 uv = SCREEN_UV, pixel = 1.0 / VIEWPORT_SIZE;
	vec3 at = place(uv, INV_PROJECTION_MATRIX);
	float far = length(at);
	float grain = fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715))) + 0.618034 * mod(floor(TIME * 60.0), 64.0)); // never the same twice, or it is seen as a pattern

	float dark = 0.0;
	if (looks > 0 && far < 14.0 && far > 0.35) { // not on the torch in the hand
		vec3 beside = slope(at, place(uv + vec2(pixel.x, 0.0), INV_PROJECTION_MATRIX), place(uv - vec2(pixel.x, 0.0), INV_PROJECTION_MATRIX));
		vec3 above = slope(at, place(uv + vec2(0.0, pixel.y), INV_PROJECTION_MATRIX), place(uv - vec2(0.0, pixel.y), INV_PROJECTION_MATRIX));
		vec3 up = normalize(cross(beside, above));
		up *= -sign(dot(up, at)); // towards the eye
		vec2 wide = min(REACH * 0.5 * vec2(PROJECTION_MATRIX[0][0], abs(PROJECTION_MATRIX[1][1])) / max(-at.z, 0.1), vec2(0.16));
		float turn = grain * TAU;
		for (int i = 0; i < looks; i++) {
			float out_ = (float(i) + 0.5 + 0.5 * grain) / float(looks);
			vec3 way = place(uv + vec2(cos(turn), sin(turn)) * wide * out_, INV_PROJECTION_MATRIX) - at;
			float near = dot(way, way);
			dark += max(dot(way, up) - 0.012 * -at.z, 0.0) / sqrt(near + 0.0004) * max(1.0 - near / (REACH * REACH), 0.0);
			turn += 2.3999632;
		}
		dark = clamp(dark / float(looks) * 3.4, 0.0, 0.85) * (1.0 - smoothstep(9.0, 14.0, far));
	}

	vec3 light = vec3(0.0);
	float clear = 1.0;
	if (steps > 0) {
		vec3 eye = CAMERA_POSITION_WORLD, way = mat3(INV_VIEW_MATRIX) * (at / far);
		float stride = min(far, FAR) / float(steps);
		for (int i = 0; i < steps; i++) {
			vec3 here = eye + way * stride * (float(i) + grain);
			float high = here.y - ground;
			vec3 drift = here * vec3(1.1, 2.2, 1.1) + vec3(TIME * 0.09, -TIME * 0.05, TIME * 0.06);
			float swathe = smoothstep(0.42, 0.7, texture(dice, drift / 64.0).r * 0.6 + texture(dice, drift * 2.3 / 64.0).r * 0.4);
			float much = thick * (0.028 + 0.55 * exp(-max(high, 0.0) * 2.6) * step(-0.15, high) * (0.12 + swathe));
			float off = distance(here, fire);
			vec3 lit = 0.30 * glow * strength * pow(max(1.0 - off / 9.0, 0.0), 2.0) / (0.35 + off) + vec3(0.004, 0.006, 0.010);
			float held = 1.0 - exp(-much * stride);
			light += clear * held * lit;
			clear *= 1.0 - held;
		}
	}
	ALBEDO = light;
	ALPHA = 1.0 - clear * (1.0 - dark);
}
