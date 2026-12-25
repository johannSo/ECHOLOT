shader_type spatial;
render_mode fog_disabled, specular_occlusion_disabled, shadows_disabled, cull_disabled;
// Wall of the shaft the capsule melts through the ice (schacht in src/entities/dive/ceiling.ts): its layers run past with uScroll.
#define LAKE_PAINT
#define LAKE_GLOW
#define LAKE_SSS vec3(.02, .07, .09)
#define LAKE_SHADOW
#include "lake.gdshaderinc"
uniform float uScroll;
uniform float uDay;
uniform float uDirt = 1.;

void lakePaint(inout StdSurface s, vec3 wL) {
	// Depth in the ice, slightly wavy layers
	float d = wL.y + uScroll, a = atan(wL.x, wL.z);
	float y = d + .5 * vn2(vec2(a * 2., d * .35)) + .14 * vn2(vec2(a * 7., d * 2.));
	float l1 = vn2(vec2(y * .45, 3.)), l2 = vn2(vec2(y * 2.3, 7.)), l3 = vn2(vec2(y * 9., 1.));
	float band = smoothstep(.55, .8, l1), fine = smoothstep(.62, .72, l2);
	const vec3 clear = vec3(.24, .42, .50), white = vec3(.78, .88, .90), dirt = vec3(.36, .22, .13);
	vec3 c = mix(clear, white, band * .75 + .25 * l3);
	c = mix(c, white, fine * .55);
	// Veins of salt and sulphur
	c = mix(c, dirt, smoothstep(.72, .80, vn2(vec2(y * .21, 11.))) * smoothstep(.35, .75, l2 * .6 + l3 * .5) * uDirt * .8);
	// Bubbles, drawn out to strings
	vec2 bq = vec2(a * 13., y * 6.), bi = floor(bq), bf = fract(bq) - .5;
	float bh = h12(bi + 3.);
	float bub = sstep(.34 * bh + .04, .02, length(bf + vec2(bh - .5, h12(bi + 9.) - .5) * .5)) * step(.55, bh) * smoothstep(.3, .6, l1);
	c = mix(c, vec3(1.), bub * .8);
	c += smoothstep(.965, 1., 1. - abs(vn2(vec2(a * 2.3 + y * .5, y * .8)) * 2. - 1.)) * .35;
	s.albedo *= 1.25 * c;
}

vec3 lakeGlow(StdSurface s, vec3 wL) {
	return vec3(.10, .36, .52) * exp(-max(0., uDay - (wL.y + uScroll)) * .12) * s.albedo * step(.001, uDay) * 1.3;
}
#include "water_body.gdshaderinc"
