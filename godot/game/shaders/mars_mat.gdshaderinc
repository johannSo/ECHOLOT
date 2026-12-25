// FIELD of src/entities/creatures/mars_mat.ts: how far the rust veil of Mars has grown, and how thick it is there.
// core/Creatures/MarsMat calculates tState, Entities/Creatures/MarsMatView sets the uniforms.
uniform sampler2D tMat : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D tState : filter_linear, repeat_disable;   // retreat 0…1
uniform vec2 uSize;    // m
uniform float uSeed;
const float T_MEAN = .569;

vec3 matAt(vec2 p) { return texture(tMat, p).rgb; }

// Growth of the veil: above 0 it is alive, its front lies at 0
float crGrow(vec2 uv) {
	vec2 m = (uv - uSeed) * uSize, e = abs(uv * 2. - 1.);
	float th = matAt(m * .31 + .13).b, th2 = matAt(m * 1.1).b, ve = matAt(m * .62).g;
	// Lobed outline: two slow fields of noise push the edge around, so the patch never reads as a rectangle
	vec2 lb = vec2(
		matAt(m * .16 + vec2(.20, .34)).b * .65 + matAt(m * .45 + vec2(.20, 0.)).b * .35,
		matAt(m * .16 + vec2(.63, 1.071)).b * .65 + matAt(m * .45 + vec2(.63, 0.)).b * .35);
	float border = min(1. - pow(pow(e.x, 3.) + pow(e.y, 3.), .3333), 1.05 - length(uv * 2. - 1. + 1.5 * (lb - T_MEAN)));
	float g = min(border * 2.4, 1.) * 1.15 - .34 - .62 * (1. - th) + .24 * (th2 - .5) + .14 * ve;
	return g - texture(tState, uv).r * (1.12 - .42 * ve - .2 * th2);
}

float crHeight(vec2 uv) {
	float g = crGrow(uv);
	if (g < -.02) return 0.;
	float t = smoothstep(0., .30, g), q = (g - .045) / .035, lip = exp(-q * q);   // rolled seam at the front
	vec2 m = (uv - uSeed) * uSize;
	float a = matAt(m * 1.25).r;
	return t * (.0035 + .0135 * a * (.35 + .65 * t) * mix(.35, 1., smoothstep(.30, .62, matAt(m * .47 + .7).b)) + .003 * matAt(m * .62).g) + lip * .0055;
}
