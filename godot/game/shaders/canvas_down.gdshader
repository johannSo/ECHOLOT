shader_type canvas_item;
// Port of .pdown in src/crew/ui/people.css: dark edge around the picture of somebody without air; the inner radius breathes.
uniform float uInner = .2;

void fragment() {
	// radial-gradient(ellipse at 50% 46%): reaches the farthest corner, so the half axes are the farther sides times the root of 2.
	float d = length((UV - vec2(.5, .46)) / (vec2(.5, .54) * 1.41421356));
	float edge = clamp((d - .58) / (.88 - .58), 0., 1.);
	COLOR = vec4(vec3(2., 3., 4.) / 255., d < .58 ? .62 * clamp((d - uInner) / (.58 - uInner), 0., 1.) : mix(.62, .95, edge));
}
