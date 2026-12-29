shader_type spatial;
// Faded damask: the pattern shines where the ground is dull. Strips that come off, water that ran down.

#include "fire.gdshaderinc"
#include "stars.gdshaderinc"

instance uniform float own = 0.0;
instance uniform float shade = 0.0; // which of the three colours; 3 = the night of the observatory, with golden stars
varying vec2 at;
uniform sampler2D photo : source_color, repeat_enable, filter_linear_mipmap_anisotropic; // of stone, for the wall behind
uniform sampler2D relief : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;

float petal(vec2 p, vec2 from, float turn, vec2 size) {
	p -= from;
	p = vec2(p.x * cos(turn) + p.y * sin(turn), p.y * cos(turn) - p.x * sin(turn));
	return length(p / size) - 1.0 + 0.35 * p.y / size.y;
}

// Mirrored left and right, as they are woven
float damask(vec2 p) {
	p.x = abs(p.x);
	float d = petal(p, vec2(0.0, 0.055), 0.0, vec2(0.022, 0.050));
	d = min(d, petal(p, vec2(0.034, 0.040), -0.75, vec2(0.014, 0.042)));
	d = min(d, petal(p, vec2(0.050, 0.004), -1.35, vec2(0.012, 0.040)));
	d = min(d, petal(p, vec2(0.030, -0.036), -2.3, vec2(0.012, 0.034)));
	d = min(d, petal(p, vec2(0.0, -0.062), PI, vec2(0.012, 0.036)));
	d = min(d, abs(length(p - vec2(0.0, 0.01)) - 0.098) / 0.004 - 1.0 + 5.0 * smoothstep(0.35, 0.6, abs(p.y) / 0.1));
	d = min(d, length(p - vec2(0.085, 0.085)) / 0.007 - 1.0);
	return max(d, -(length(p - vec2(0.0, 0.05)) / 0.008 - 1.0));
}

void vertex() {
	at = VERTEX.xy;
}

void fragment() {
	vec2 size = vec2(0.22, 0.30), p = at;
	vec2 cell = p / size;
	float column = floor(cell.x + 0.5);
	vec2 q = vec2((fract(cell.x + 0.5) - 0.5) * size.x, (fract(cell.y + 0.5 * mod(column, 2.0)) - 0.5) * size.y);
	float d = damask(q), soft = fwidth(d) + 0.05, woven = 1.0 - smoothstep(-soft, soft, d);
	vec3 ground = shade < 0.5 ? vec3(0.055, 0.105, 0.075) : shade < 1.5 ? vec3(0.16, 0.040, 0.040) : vec3(0.050, 0.075, 0.125);
	vec3 thread = shade < 0.5 ? vec3(0.17, 0.215, 0.12) : shade < 1.5 ? vec3(0.32, 0.135, 0.085) : vec3(0.15, 0.185, 0.235);
	vec2 sky = p * 7.0, star = star_at(floor(sky));
	float large = 0.10 + 0.20 * pow(star_hash(floor(sky) + 21.0), 3.0), gold = shade < 2.5 ? 0.0 : pointed(sky - star, large, large > 0.19 ? 8.0 : 5.0, 0.012 + fwidth(sky.x));
	if (shade > 2.5) {
		ground = vec3(0.016, 0.027, 0.080);
		thread = vec3(0.62, 0.43, 0.16);
		woven = gold;
	}
	float fine = fire_noise(vec3(p * 160.0, 1.0)), worn = fire_noise(vec3(p * 3.0, own * 50.0)) * 0.65 + fire_noise(vec3(p * 11.0, own * 50.0)) * 0.35;
	vec3 paper = mix(ground, thread, woven * mix(0.9, 0.4, worn)) * (0.75 + 0.5 * worn) * (0.88 + 0.24 * fine);
	// Water from above, darker at its rim
	float ran = fire_noise(vec3(p.x * 4.0, p.y * 0.5, own * 80.0)) + 0.35 * p.y - 0.06 * fire_noise(vec3(p * 14.0, 4.0));
	float wet = smoothstep(0.80, 0.84, ran);
	paper = mix(paper, paper * vec3(0.62, 0.52, 0.38), wet) * (1.0 - 0.5 * smoothstep(0.03, 0.0, abs(ran - 0.81)));
	// Torn off: what is behind it is grey, its rim is pale
	float tear = fire_noise(vec3(p.x * 2.3, p.y * 1.3, own * 33.0)) * 0.7 + fire_noise(vec3(p * 9.0, own * 33.0)) * 0.24 + fire_noise(vec3(p * 41.0, own * 33.0)) * 0.06;
	float off = smoothstep(0.735, 0.742, tear), rim = smoothstep(0.727, 0.735, tear) * (1.0 - off);
	float seam = smoothstep(0.0035, 0.0, abs(fract(p.x / 0.44 + 0.25) - 0.5) * 0.44);
	paper = mix(paper, vec3(0.42, 0.37, 0.28), rim * 0.55) * (1.0 - 0.45 * seam);
	vec3 behind = mix(vec3(0.17, 0.145, 0.11), vec3(0.25, 0.22, 0.17), worn) * texture(photo, p * 0.8 + own).g / 0.19;
	behind *= 1.0 - 0.55 * smoothstep(0.765, 0.742, tear); // the paper throws a shadow on it
	ALBEDO = mix(paper, behind, off);
	vec2 bent = (texture(relief, p * mix(0.35, 0.8, off) + own).xy * 2.0 - 1.0) * mix(0.25, 0.9, off);
	NORMAL = normalize(TANGENT * bent.x + BINORMAL * bent.y + NORMAL);
	ROUGHNESS = mix(0.9, 0.5, woven * (1.0 - worn) * (1.0 - off));
	METALLIC = 0.6 * gold * (1.0 - off);
	SPECULAR = 0.35;
}
