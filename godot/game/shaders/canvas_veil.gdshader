shader_type canvas_item;
// Port of .fixveil in src/crew/ui/repair.css: ice at the edges of the window, or lines and a rolling bar as with bad reception.
uniform vec2 uSize = vec2(1920., 1080.); // px
uniform float uRem = 16.; // px
uniform float uIce = 1.;

float ramp(float a, float b, float x) {
	return clamp((x - a) / (b - a), 0., 1.);
}

// Distance from the middle in parts of the half axes, all in parts of the picture.
float at(vec2 p, vec2 middle, vec2 axes) {
	return length((p - middle) / axes);
}

void fragment() {
	if (uIce > .5) {
		float edge = at(UV, vec2(.47, .52), vec2(.62, .6));
		vec4 a = edge < .68 ? vec4(vec3(214., 229., 238.) / 255., .24 * ramp(.45, .68, edge))
			: vec4(mix(vec3(214., 229., 238.), vec3(222., 235., 242.), ramp(.68, 1., edge)) / 255., mix(.24, .62, ramp(.68, 1., edge)));
		float b = .6 * max(0., 1. - at(UV, vec2(.84, .16), vec2(.34, .4)));
		float c = .55 * max(0., 1. - at(UV, vec2(.1, .88), vec2(.3, .36)));
		vec3 frost = vec3(226., 238., 244.) / 255.;
		// The first of the list lies on top.
		vec4 sum = vec4(frost * c, c);
		sum = vec4(frost * b, b) + sum * (1. - b);
		sum = vec4(a.rgb * a.a, a.a) + sum * (1. - a.a);
		COLOR = vec4(sum.rgb / max(sum.a, 1e-4), sum.a * COLOR.a);
	} else {
		float line = mod((1. - UV.y) * uSize.y / uRem, .32);
		vec4 over = line < .13 ? vec4(vec3(4., 6., 8.) / 255., .42) : vec4(vec3(160., 175., 185.) / 255., .07);
		// The bar: a picture 1.6 times as high as the window that repeats and moves up by its height in 3.4 s.
		float roll = 1. - fract(UV.y / 1.6 + fract(TIME / 3.4));
		float bar = .13 * ramp(.4, .46, roll) * (1. - ramp(.5, .58, roll));
		float alpha = over.a + bar * (1. - over.a);
		COLOR = vec4((over.rgb * over.a + vec3(190., 205., 215.) / 255. * bar * (1. - over.a)) / alpha, alpha * COLOR.a);
	}
}
