shader_type spatial;
render_mode blend_mix, depth_draw_never, shadows_disabled, cull_disabled;
// A quarter of a cobweb on a square 0..1 x 0..1: threads run from the corner at (0, 0), torn rings hang between them.

varying vec2 at;
varying flat float own;

float hash(float n) {
	return fract(sin(n * 12.9898 + own * 78.233) * 4375.5453);
}

void vertex() {
	own = INSTANCE_CUSTOM.r * 9.0;
	at = VERTEX.xy;
	float loose = at.x * at.y * 4.0 * (1.0 - at.x * 0.6) * (1.0 - at.y * 0.6);
	VERTEX.z += loose * (0.8 + 0.25 * sin(TIME * 0.9 + own * 5.0) + 0.1 * sin(TIME * 2.3 + own * 11.0)); // hangs, and stirs in the draught
}

const float SPOKES = 7.0;

// Where a thread runs, in sectors: not evenly spun
float spun(float spoke) {
	return spoke + (spoke < 0.5 || spoke > SPOKES - 0.5 ? 0.0 : (hash(spoke) - 0.5) * 0.6);
}

float thread(float away, float width, float pixel) {
	return (1.0 - smoothstep(width, width + pixel, away)) * min(1.0, 2.0 * width / pixel + 0.25);
}

void fragment() {
	float r = length(at), turn = atan(at.y, at.x) / (PI / 2.0) * SPOKES, pixel = fwidth(r) + 0.0005;
	float sector = clamp(floor(turn), 0.0, SPOKES - 1.0);
	sector += turn < spun(sector) ? -1.0 : turn > spun(sector + 1.0) ? 1.0 : 0.0;
	float f = clamp((turn - spun(sector)) / (spun(sector + 1.0) - spun(sector)), 0.0, 1.0);
	float reach = mix(0.55 + 0.45 * hash(sector + 20.0), 0.55 + 0.45 * hash(sector + 21.0), step(0.5, f)); // how far the nearer thread goes
	float spoke = thread(min(f, 1.0 - f) * r * PI / 2.0 / SPOKES, 0.0008, pixel) * step(r, reach) * (1.0 - 0.6 * r / reach);
	float hanging = r * (1.0 + 0.55 * f * (1.0 - f)), ring = hanging / 0.085 + 0.35 * hash(floor(hanging / 0.085) + 40.0);
	float whole = step(0.24, hash(floor(ring + 0.5) * 7.0 + sector)) * step(hanging, reach * 0.93) * step(0.06, r);
	float web = max(spoke, thread(abs(fract(ring + 0.5) - 0.5) * 0.085, 0.0008, pixel) * whole * 0.75);
	web = max(web, 0.07 * whole * (1.0 - r)); // dust
	ALBEDO = vec3(0.62, 0.61, 0.57);
	ROUGHNESS = 1.0;
	ALPHA = web * 0.6;
}

void light() {
	DIFFUSE_LIGHT += LIGHT_COLOR * ATTENUATION * 0.35; // threads catch light from everywhere
}
