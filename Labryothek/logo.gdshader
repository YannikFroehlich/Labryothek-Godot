shader_type canvas_item;
// The lines of a logo: dim until the light has come by, and at last a gleam runs over them. All of it in pixels of the line's own place.

uniform float lit = 10000.0; // up to where there was light
uniform float gleam = -10000.0;
varying float at;

void vertex() {
	at = VERTEX.x + 0.35 * VERTEX.y;
}

void fragment() {
	float light = mix(0.38, 1.0, smoothstep(lit + 90.0, lit - 40.0, at));
	float ray = (at - gleam) / 70.0;
	COLOR.rgb = COLOR.rgb * light + 0.45 * exp(-ray * ray);
}
