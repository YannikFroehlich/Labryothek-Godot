shader_type spatial;
// The thing that burns in the chest of the ghost: embers under a crust, brighter with every beat.

uniform float pulse = 0.0;
uniform float rage = 0.0;
varying vec3 at;

float hash(vec3 p) {
	p = fract(p * 0.1031);
	p += dot(p, p.zyx + 31.32);
	return fract((p.x + p.y) * p.z);
}

float noise(vec3 p) {
	vec3 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(mix(hash(i), hash(i + vec3(1, 0, 0)), f.x), mix(hash(i + vec3(0, 1, 0)), hash(i + vec3(1, 1, 0)), f.x), f.y),
	           mix(mix(hash(i + vec3(0, 0, 1)), hash(i + vec3(1, 0, 1)), f.x), mix(hash(i + vec3(0, 1, 1)), hash(i + vec3(1, 1, 1)), f.x), f.y), f.z);
}

void vertex() {
	at = vec3(UV * 90.0, 0.0);
	VERTEX += NORMAL * 0.004 * exp(-7.0 * pulse);
}

void fragment() {
	float slow = noise(at + vec3(0.0, 0.0, TIME * 0.7)), fine = noise(at * 2.7 - vec3(0.0, TIME * 0.9, 0.0));
	float crack = 1.0 - smoothstep(0.0, 0.22, abs(slow - 0.5) * (0.7 + fine));
	float beat = exp(-7.0 * pulse) + 0.6 * exp(-9.0 * fract(pulse - 0.24));
	ALBEDO = vec3(0.02, 0.008, 0.006);
	ROUGHNESS = 0.5;
	float core = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
	EMISSION = (mix(vec3(0.5, 0.02, 0.0), vec3(1.0, 0.36, 0.06), crack) * (0.25 + 1.5 * crack) + vec3(0.5, 0.05, 0.0) * core) * (0.7 + 1.5 * beat) * (1.0 + rage);
}
