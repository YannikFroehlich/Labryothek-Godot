shader_type spatial;
// Wood that burns, and what is left of it: coal and grey ash with fire in the cracks. It breathes.

#include "fire.gdshaderinc"

uniform float ash = 0.0; // 0 = a log, 1 = the bed below
varying vec3 at;

void vertex() {
	at = VERTEX;
}

void fragment() {
	float fine = fire_noise(at * 210.0), rough = fire_noise(at * vec3(34.0, 60.0, 60.0)), slow = fire_noise(at * 14.0 + vec3(0.0, TIME * 0.22, 0.0));
	float crack = pow(1.0 - abs(2.0 * fire_noise(at * vec3(42.0, 78.0, 78.0) + 9.0) - 1.0), mix(5.0, 2.0, ash));
	float grey = smoothstep(0.5, 0.85, fine * 0.4 + rough * 0.6) * mix(0.6, 1.0, ash);
	ALBEDO = mix(mix(vec3(0.030, 0.018, 0.012), vec3(0.075, 0.045, 0.028), rough), vec3(0.24, 0.225, 0.205), grey) * (0.6 + 0.6 * fine);
	ROUGHNESS = 0.97;
	float hot = crack * smoothstep(0.25, 0.75, slow + 0.15 * sin(TIME * 1.3 + rough * 12.0)) * (1.0 - 0.75 * grey);
	EMISSION = mix(vec3(1.0, 0.09, 0.01), vec3(1.0, 0.42, 0.09), hot) * hot * mix(1.6, 2.2, ash);
}
