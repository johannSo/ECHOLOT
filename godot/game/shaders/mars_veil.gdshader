shader_type spatial;
render_mode skip_vertex_transform, blend_premul_alpha, depth_draw_never, cull_front, fog_disabled;
// Front faces are those of three.js, anticlockwise (Render/Creatures/CreatureArt).
// Rust veil of Mars (src/entities/creatures/mars_mat.ts): a living film on shaded rock that draws back from the lamp
#define CR_F0 .030
#define CR_ROUGHNESS .3
#include "flesh.gdshaderinc"
#include "mars_mat.gdshaderinc"

uniform sampler2D tNormal : filter_linear_mipmap_anisotropic, repeat_enable;

varying vec2 vU;
varying vec3 vView;   // axes of the camera

void vertex() {
	vU = UV;
	vec3 rel = (MODEL_MATRIX * vec4(VERTEX + NORMAL * (crHeight(UV) + .0015), 1.)).xyz - uScene;
	NORMAL = mat3(VIEW_MATRIX) * normalize(mat3(MODEL_MATRIX) * NORMAL);
	VERTEX = vView = mat3(VIEW_MATRIX) * rel;
}

void crPaint(inout CrSurface s, vec3 view) {
	float g = crGrow(vU);
	vec2 m = (vU - uSeed) * uSize, e = .0016 / uSize;
	vec3 a = matAt(m * 1.25), b = matAt(m * 4.3 + .37), fn = texture(tNormal, m * 3.).rgb;
	float h0 = crHeight(vU) + .0011 * b.r;
	float hx = crHeight(vU + vec2(e.x, 0.)) + .0011 * matAt((m + vec2(.0016, 0.)) * 4.3 + .37).r - h0;
	float hy = crHeight(vU + vec2(0., e.y)) + .0011 * matAt((m + vec2(0., .0016)) * 4.3 + .37).r - h0;
	vec3 px = dFdx(vView), py = dFdy(vView);
	vec2 ux = dFdx(vU), uy = dFdy(vU);
	float det = sign(ux.x * uy.y - ux.y * uy.x);
	vec3 T = normalize((px * uy.y - py * ux.y) * det + 1e-9), B = normalize((py * ux.x - px * uy.x) * det + 1e-9);
	vec3 N = normalize(s.normal - clamp((T * hx + B * hy) / .0016, -1.1, 1.1));
	s.normal = N = normalize(N + (T * (fn.x - .5) + B * (fn.y - .5)) * .35);
	s.nv = max(dot(N, view), .05);
	// Front and seam never narrower than a pixel
	float t = smoothstep(0., .30, g), wr = mix(.62, a.r, mix(.35, 1., smoothstep(.30, .62, matAt(m * .47 + .7).b)));
	float fw = min(fwidth(g), .12), lw = max(.04, fw), q = (g - .05) / lw, lip = exp(-q * q) * .04 / lw;
	vec3 base = vec3(.040, .016, .010), rust = mix(vec3(.130, .032, .012), vec3(.31, .090, .026), smoothstep(.25, .85, wr * .75 + .35 * b.r)), young = vec3(.50, .20, .060);
	vec3 c = mix(base, rust, smoothstep(.10, .55, wr + .25 * a.g));
	c = mix(c, vec3(.24, .115, .045), .55 * smoothstep(.5, .95, a.g) * t);
	c = mix(young, c, smoothstep(.02, .20, g));
	c = mix(c, vec3(.62, .36, .17), lip * .55);
	c *= .72 + .55 * matAt(m * .31 + .13).b;
	c *= mix(.72, 1., smoothstep(.15, .55, wr));
	// What it leaves behind: a dark, drying stain of magnetite
	vec2 eb = abs(vU * 2. - 1.);
	float stain = smoothstep(-.34, -.02, g + .10 * (b.r - .5)) * (1. - smoothstep(.78, 1., max(eb.x, eb.y) + .12 * (a.b - .5)));
	float alive = smoothstep(-max(.012, fw), max(.006, .5 * fw), g);
	s.colour = mix(base * 1.2, c, alive);
	s.cover = mix(stain * (.35 + .35 * b.r), mix(.80, .985, t), alive);
	// Slime: smooth in the hollows, taut over the folds
	float wet = alive * (.55 + .45 * (1. - smoothstep(.2, .75, wr)));
	s.roughness = mix(.75, .20, wet) + .12 * b.g;
	s.spec = max(alive, .5 * stain);   // no highlights where there is neither veil nor stain
	s.thin = .12 * alive;
	s.volume = .15 * alive;
	s.through = vec3(1., .35, .12);
	s.wrap = .12;
}
#include "flesh_body.gdshaderinc"
