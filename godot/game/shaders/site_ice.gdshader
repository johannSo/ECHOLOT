shader_type spatial;
render_mode ambient_light_disabled, specular_disabled, fog_disabled, cull_back;
// iceMaterial of src/entities/sites/icekit.ts: broken ice as flat faces with a bevel, veils and cracks at a seeming depth,
// edges that let light through, frost and salt. The meshes are made by core/World/Sites/IceMesh; the numbers are an IceLook.
// CUSTOM0: distance to the edge of the face, height above the ground, how fresh the break is, random number of the block.
#include "surf.gdshaderinc"
#include "noise.gdshaderinc"

uniform sampler2DArray uDetA : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2DArray uDetN : filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 uSizes = vec3(2.);
uniform float uPix = .001;   // size of a pixel at a distance of 1 m
uniform vec3 uOld;
uniform vec3 uFresh;
uniform vec3 uFrost;
uniform vec3 uStain;
uniform vec4 uK;     // height of the stained foot in m, strength of the veins, frost on level faces, level bands
uniform vec4 uS;     // roughness, gloss, light scattered inside, glow of the edges
uniform float uGl;   // glint
uniform vec2 uPit = vec2(-1e6, 0.);   // edge of a crevice: height, loss of light from the sky per metre below it

// Casts into shadow maps of these half widths in m
instance uniform float uCastWithin = 1e9;
instance uniform float uCastBeyond = 0.;

varying vec3 vRel;
varying flat vec3 vN;
varying vec4 vE;
varying vec3 vP;
varying flat vec3 vNl;
varying vec3 vSun;   // from fragment() to light()

void vertex() {
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
	vN = mat3(MODEL_MATRIX) * NORMAL;
	vNl = NORMAL;
	vE = CUSTOM0;
	vP = VERTEX;
	if (IN_SHADOW_PASS) {
		float half_width = 1. / abs(PROJECTION_MATRIX[0][0]);
		if (half_width > uCastWithin || half_width < uCastBeyond) VERTEX = vec3(0.);
	}
}

float fb(vec3 p) { return vn3(p) * .55 + vn3(p * 2.3 + 7.) * .3 + vn3(p * 5.1 + 3.) * .15; }

// Straight, healed breaks: families of planes, one per strip with a random place and length
float seams(vec3 p, float L, float w, float sd) {
	float s = 0.;
	for (int k = 0; k < 3; k++) {
		float fk = float(k) + sd;
		vec3 d = normalize(vec3(sin(fk * 2.4 + .6), .55 * sin(fk * 4.1), cos(fk * 2.4 + .6)));
		vec3 g = normalize(cross(d, vec3(.3, 1., .2)));
		float t = dot(p, d) / L + .05 * sin(dot(p, g) * 2.1 / L + fk), i = floor(t), h = h12(vec2(i, fk * 7.));
		float x = abs(t - i - .2 - .6 * h) * L;
		float on = step(.35, h12(vec2(i + 31. * floor(dot(p, g) / (L * 2.3) + h * 9.), fk * 3.)));
		float f = fwidth(t) * L + 1e-5;
		s = max(s, on * sstep(w + f, w * .2, x) * min(1., w * 2. / f));
	}
	return s;
}

// Smaller breaks on the face: cells with a tilt of their own. xy = tilt, z = distance to the border, w = random
vec4 chips(vec2 p) {
	vec2 n = floor(p), f = p - n, id = vec2(0.);
	float d1 = 9., d2 = 9.;
	for (int j = -1; j <= 1; j++) {
		for (int i = -1; i <= 1; i++) {
			vec2 g = vec2(float(i), float(j)), r = g + vec2(h12(n + g), h12(n + g + 41.7)) - f;
			float d = dot(r, r);
			if (d < d1) {
				d2 = d1;
				d1 = d;
				id = n + g;
			} else if (d < d2) {
				d2 = d;
			}
		}
	}
	return vec4(h12(id + 3.3) - .5, h12(id + 9.1) - .5, sqrt(d2) - sqrt(d1), h12(id + 17.7));
}

void fragment() {
	vec3 V = normalize(-vRel), up = normalize(vRel - uPlanet.xyz), N0 = normalize(vN);
	if (!FRONT_FACING) N0 = -N0;
	float dist = length(vRel), px = dist * uPix;
	vec3 nl = normalize(vNl);
	// Plane of the face: u level, v uphill
	vec3 tl = abs(nl.y) > .985 ? vec3(1., 0., 0.) : normalize(cross(vec3(0., 1., 0.), nl)), bl = cross(nl, tl);
	vec2 uv = vec2(dot(vP, tl), dot(vP, bl));
	vec3 T = normalize(cross(up, N0) + vec3(1e-4, 0., 2e-4)), B = cross(N0, T);
	float e = vE.x, h = vE.y, steep = 1. - smoothstep(.45, .8, nl.y);
	// Bevel: the normal tilts outwards at the edge
	vec3 qx = dFdx(vRel), qy = dFdy(vRel);
	float ex = dFdx(e), ey = dFdy(e);
	vec3 r1 = cross(qy, N0), r2 = cross(N0, qx);
	float det = dot(qx, r1);
	vec3 gr = (r1 * ex + r2 * ey) * sign(det) / max(abs(det), 1e-12);
	float gl = length(gr);
	gr = gl > 1e-4 ? gr / gl : vec3(0.);
	float wob = vn2(uv * 1.7 + vE.w * 31.), bt = .018 + .10 * wob * wob, bw = max(bt, px * .9), bev = exp(-e / bw) * min(1., bt / bw);
	vec3 w = vP * vec3(1., .8, 1.);
	float n1 = fb(w * .55 + vE.w * 9.), n2 = fb(w * 2.6);
	// Fine grain from the pictures of rock and ground of the terrain
	float s = uSizes.z * 1.4, fd = sstep(s * 50., s * 8., dist);
	vec2 q = uv / s + vE.w * 7.;
	vec4 dt = texture(uDetA, vec3(q, 2.));
	vec3 dn = texture(uDetN, vec3(q, 2.)).xyz * 2. - 1., d2 = texture(uDetN, vec3(uv / uSizes.x * .5, 0.)).xyz * 2. - 1.;
	// Smaller faces in the large one: two scales, stretched upright on steep walls
	vec2 cu = (uv + .35 * vec2(vn2(uv * .8), vn2(uv * .8 + 9.))) * mix(vec2(1.), vec2(1., .55), steep) + vE.w * 37.;
	float cf1 = sstep(.9, .25, px), cf2 = sstep(.25, .06, px);
	vec4 c1 = chips(cu * .62) * cf1, c2 = chips(cu * 2.3 + 5.) * cf2;
	float cs = .35 + .65 * steep;
	float ck = (sstep(.10 + px, .0, c1.z) * cf1 + .6 * sstep(.12 + px * 3., .0, c2.z) * cf2 * step(.35, c1.w)) * cs;
	vec2 md = (c1.xy * .62 + c2.xy * .42 * step(.3, c1.w)) * cs + vec2(n1 - .5, vn2(uv * .9 + 3.) - .5) * .16;   // like shells
	vec3 N = normalize(N0 - gr * bev * .75 + T * (md.x - dn.x * .35 * fd - d2.x * .25 * fd * steep) + B * (md.y - dn.y * .35 * fd - d2.y * .25 * fd * steep));
	{
		float k = dot(N, V);
		if (k < .04) N = normalize(N + V * (.04 - k));
	}

	// ---- Colour ----
	float fr = clamp(vE.z + (n1 - .5) * .7, 0., 1.) * steep;
	vec3 alb = mix(uOld, uFresh, fr * .85);
	// Veils and cracks at a seeming depth: they move with the view
	vec3 Vl = vec3(dot(V, T), dot(V, B), max(dot(V, N0), .25)), deep = vP - (tl * Vl.x + bl * Vl.y) / Vl.z * .35 - nl * .35;
	float ve = seams(deep, 2.6, .03, 1.) * .8 + seams(vP + 7., 1.1, .012, 4.) * .45, cloud = smoothstep(.35, .75, fb(deep * .9 + 4.));
	alb = mix(alb, uOld * 1.08, cloud * .45 * steep);
	alb *= .86 + .28 * mix(.5, c1.w, cf1);
	alb += ve * steep * .16 * sstep(260., 30., dist);
	alb = mix(alb, uFrost, ck * .30);
	alb *= mix(1., .62 + .76 * dt.a, .5 * fd);
	// Distant walls: upright ribs and layers, or large faces would look smooth
	{
		float ra = vn2(vec2(uv.x * .35 + vE.w * 9., uv.y * .06)), rb = vn2(vec2(uv.x * .9 + vE.w * 23., uv.y * .16 + 4.)), k = steep * uS.w * sstep(2.4, 1., px);
		alb *= mix(1., (.70 + .5 * ra) * (.80 + .4 * rb), k);
		N = normalize(N + T * ((ra - .5) * .55 + (rb - .5) * .45) * k);
	}
	// Level bands (layers of salt and clear ice)
	if (uK.w > 0.) {
		float y = vP.y + .8 * n1 + .03 * vP.x + .02 * vP.z, a = max(vn2(vec2(y * .55, 3.)), .92 * vn2(vec2(y * .13, 17.))), b = vn2(vec2(y * 2.3, 9.)), c = vn2(vec2(y * 7., 1.));
		alb *= 1. - uK.w * steep * (.55 * smoothstep(.45, .75, a) + .3 * smoothstep(.5, .8, b) + .15 * c);
		alb = mix(alb, uStain * 1.2, uK.w * steep * .5 * smoothstep(.66, .8, b) * smoothstep(.4, .6, n2));
	}
	// Salt: risen at the foot, and in veins
	float zu = vn2(vec2(uv.x * .55 + vE.w * 17., 3.));
	float st = (1. - smoothstep(0., uK.x * (.25 + 3.4 * zu * zu * zu + 1.2 * n1), h + (n2 - .4) * uK.x)) * (.30 + .6 * n2)
		+ uK.y * steep * (.8 * ve * smoothstep(.35, .6, n1) + ck * smoothstep(.5, .72, n1 * .7 + n2 * .3) + .55 * smoothstep(.62, .8, n1) * (1. - smoothstep(0., 3., h)));
	alb = mix(alb, uStain * (.75 + .6 * n2), clamp(st, 0., .92));
	// Frost and snow on everything that faces upwards
	float fro = uK.z * smoothstep(.42, .80, nl.y + (n2 - .5) * .5 + (dt.a - .5) * .25 * fd);
	alb = mix(alb, uFrost * (.90 + .2 * n2), fro);
	// Edge: crushed, bright ice
	float et = .05 + .16 * wob, ew = max(et, px * 1.2), eg = exp(-e / ew) * min(1., et / ew), salt = clamp(st, 0., 1.);
	alb = mix(alb, max(uFrost, alb), eg * .55 * uS.w * (1. - .6 * salt));

	// ---- Light ----
	// "lit" is the share of the sun without the shadow maps; these multiply vSun in light().
	float gn = dot(N0, uSunDir), lit = gn > -.15 ? 1. : 0.;
	if (lit > 0.) lit *= farShadow(vRel + N0 * 2., up, 0.);
	float hor = smoothstep(-.09, 0., dot(up, uSunDir) + .045);
	lit *= hor * smoothstep(-.06, .05, gn);
	float rg = mix(uS.x * (.7 + .6 * n2), .85, max(fro, salt));
	vec4 M = vec4(.05, clamp(rg, .12, 1.), uS.y * (1. - .85 * max(fro, salt)), uS.z * (1. - .5 * salt));
	vec3 sun = surfBRDF(alb, N, V, uSunDir, M) * uSunColor * lit;
	float ao = mix(.45, 1., smoothstep(-.1, .9, h)) * (.75 + .25 * smoothstep(0., .5, e)), pit = exp(-uPit.y * max(0., uPit.x - vP.y));
	vec3 am = (uAmbSky * skyVis(N, up) + uAmbGround * (.09 + .60 * (.5 - .5 * dot(N, up)))) * pit;
	vec3 col = alb / ECHO_PI * am * ao * vec3(.94, .99, 1.12);
	// Light in the ice: scattered through from the side of the sun, more at thin edges; against the light they glow
	float th = exp(-e * 1.1) * sstep(.6, .15, px), bk = pow(max(0., dot(-V, uSunDir)), 3.);
	vec3 inside = uS.w * uSunColor * hor * vec3(.40, .70, 1.) * (1. - .8 * salt) * (.35 + .65 * smoothstep(-.6, .3, gn)) * smoothstep(-.1, 1.2, h);
	col += inside * (.012 + .05 * th * (1. - smoothstep(-.2, .5, gn)) * (.5 + 2. * bk) + .030 * fr);
	sun -= inside * .030 * fr * lit;   // fresh breaks glow where no sun falls on them
	// Glint
	if (uGl > 0. && dist < 32. && lit > 0.) {
		float gs = exp2(ceil(log2(max(px * 1.6, .004))));
		vec2 c = floor(uv / gs), f = fract(uv / gs) - .5;
		vec3 r = vec3(h12(c), h12(c + 71.3), h12(c + 153.7)), g = normalize(N + (T * (r.x - .5) + B * (r.y - .5)) * 1.5);
		sun += uSunColor * lit * uGl * smoothstep(.9993, .9999, dot(g, normalize(uSunDir + V))) * step(.5, r.z) * sstep(.25, .02, dot(f, f)) * 3. * sstep(32., 8., dist);
	}
	{
		vec3 R = reflect(-V, N);
		float f = (.03 + .97 * pow(1. - max(dot(N, V), 0.), 5.)) * M.z * (1. - M.y * .8);
		col += uAmbSky * pit * f * smoothstep(-.1, .3, dot(R, up)) / ECHO_PI;
	}
	for (int i = 0; i < 2; i++) {
		vec3 L, light = lampIrradiance(i, vRel, L);
		if (light.r + light.g + light.b > 0.) col += (surfBRDF(alb, N, V, L, M) + vec3(.10, .22, .34) * .10 * (.3 + th)) * light;
	}
	vSun = sun;
	ALBEDO = vec3(0.);
	SPECULAR = 0.;
	ROUGHNESS = 1.;
	EMISSION = col;
}

void light() {
	if (LIGHT_IS_DIRECTIONAL) SPECULAR_LIGHT += vSun * ATTENUATION;
}
