shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, depth_test_disabled, shadows_disabled, cull_front, fog_disabled;
// Moonlight that stands in the misty air behind a window: what comes through every pane goes on slantwise to the floor, and the leads
// between them cut it into sheets. Marched through a box that has the middle of the window at its origin, z into the room.

#include "fire.gdshaderinc"

uniform sampler2D depth : hint_depth_texture, repeat_disable, filter_nearest;
#if CURRENT_RENDERER == RENDERER_COMPATIBILITY // OpenGL, for very old PCs, counts from -1
#define DEPTH_OF(z) ((z) * 2.0 - 1.0)
#else
#define DEPTH_OF(z) (z)
#endif
uniform float steep = 1.05;
const vec2 opening = vec2(0.19, 0.5); // half
uniform vec3 low; // the box
uniform vec3 high;
uniform vec2 lamp = vec2(9.0, 13.0);     // from here to there the real light goes out
uniform float seen = 48.0;
instance uniform float own = 0.0;
instance uniform float iron = 0.0;      // 1 = five bars instead of leads
varying vec3 at;
varying flat vec3 eye;

void vertex() {
	VERTEX += (low + high) * 0.5; // the box hangs in front of the window, not round it
	at = VERTEX;
	eye = (inverse(MODEL_MATRIX) * vec4(CAMERA_POSITION_WORLD, 1.0)).xyz;
}

float stripe(float x, float half_wide, float soft) {
	return 1.0 - smoothstep(half_wide - soft, half_wide + soft, abs(x)) * 1.0;
}

// How much comes through the window at q and gets to z
float through(vec2 q, float z) {
	float soft = 0.006 + 0.045 * z;
	float inside = stripe(q.x, opening.x, soft) * stripe(q.y, opening.y, soft * 1.6);
	if (inside <= 0.0) {
		return 0.0;
	}
	float cut = 0.0, blur = 0.007 + 0.022 * z;
	if (iron > 0.5) {
		float bar = (fract((q.x + opening.x) / (2.0 * opening.x) * 5.0) - 0.5) * 2.0 * opening.x / 5.0;
		cut = stripe(bar, 0.012, blur) + stripe(abs(q.y) - 0.28, 0.018, blur);
	} else {
		cut = stripe(q.x, 0.009, blur) + stripe((fract(q.y * 2.0 / opening.y + 0.5) - 0.5) * opening.y * 0.5, 0.008, blur) * step(abs(q.y), 0.4);
	}
	return inside * (1.0 - min(cut, 1.0) * exp(-0.35 * z));
}

void fragment() {
	vec3 way = at - eye;
	float whole = length(way);
	way /= whole;
	// Only as far as something solid
	vec4 solid = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, DEPTH_OF(texture(depth, SCREEN_UV).x), 1.0);
	float reach = whole * (solid.z / solid.w) / VERTEX.z;
	vec3 safe = mix(way, vec3(1e-5), lessThan(abs(way), vec3(1e-5)));
	vec3 one = (low - eye) / safe, two = (high - eye) / safe, enter = min(one, two), leave = max(one, two);
	float near = max(0.0, max(enter.x, max(enter.y, enter.z))), far = min(min(leave.x, min(leave.y, leave.z)), reach);
	float lit = 0.0;
	if (far > near) {
		const int steps = 20;
		float stride = (far - near) / float(steps), jitter = fract(52.9829189 * fract(dot(floor(FRAGCOORD.xy), vec2(0.06711056, 0.00583715))) + 0.61803 * mod(floor(TIME * 60.0), 32.0));
		for (int i = 0; i < steps; i++) {
			vec3 p = eye + way * (near + (float(i) + jitter) * stride);
			vec2 q = vec2(p.x, p.y + steep * p.z); // where this light came through the wall
			float inside = through(q, p.z);
			if (inside <= 0.0) {
				continue;
			}
			// Mist drifts through it
			vec3 drift = p * vec3(2.6, 2.1, 2.6) + vec3(0.05 * TIME, -0.03 * TIME, 0.02 * TIME) + own * 30.0;
			float mist = fire_noise(drift) * 0.62 + fire_noise(drift * 2.7 + 7.0) * 0.38;
			lit += inside * (0.25 + 1.5 * mist * mist * 1.6) * exp(-0.42 * p.z) * stride * smoothstep(0.1, 1.5, distance(p, eye)); // whoever stands in it is not blinded
		}
	}
	float against = 0.75 + 1.3 * pow(max(dot(way, normalize(vec3(0.0, steep, -1.0))), 0.0), 3.0); // brighter towards the moon
	// Where it falls on something, once the real light is too far away
	vec3 end = eye + way * reach;
	float away = length(eye), fallen = end.z > 0.1 && all(greaterThan(end, low - 0.05)) && all(lessThan(end, high + 0.05)) ? through(vec2(end.x, end.y + steep * end.z), end.z) * smoothstep(lamp.x, lamp.y, away) : 0.0;
	ALBEDO = vec3(0.40, 0.58, 1.0) * (lit * against + 0.32 * fallen) * smoothstep(seen, seen * 0.7, away);
	ALPHA = 1.0;
}
