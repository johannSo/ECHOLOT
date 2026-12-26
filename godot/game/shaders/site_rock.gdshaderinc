// rockMaterial of src/entities/sites/common.ts: rocks and blocks of a place, with reflection, shadows and colour of the ground
// as terrain and scattered rocks have them. Render/SiteRockMaterials makes the materials. Points carry in CUSTOM0 the height
// above the ground, the share of the sky and the brightness of the ground (core/World/Sites/SitePlan.Rocks). Variants:
//   ORM      picture with occlusion and roughness      VCOL    colours of the points
//   VOLUME   light inside of a cave, from a volume     STRATA  layers instead of visible repetition of the picture
//   SEEP     a place where water seeps out             DOUBLE  both sides are seen (with cull_disabled)
#include "surf.gdshaderinc"
#include "noise.gdshaderinc"
#include "world_map.gdshaderinc"
#ifdef VOLUME
#include "site_volume.gdshaderinc"
#endif

uniform sampler2D uCol : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D uNor : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
#ifdef ORM
uniform sampler2D uOrm : filter_linear_mipmap_anisotropic, repeat_enable;
#endif
uniform sampler2D uMap : source_color, filter_linear_mipmap, repeat_enable;
uniform float uMapGain = 1.;
uniform vec4 uR;     // share of the colour of the ground, dust on top, brightness, height of the dust at the foot in m
uniform vec4 uR2;    // mean brightness of uCol, relief, light scattered inside
uniform vec4 uSf;    // moon dust, roughness, gloss
uniform vec3 uCl = vec3(1.);
uniform vec2 uSt;    // strength of the layers, their scale in 1/m
uniform vec4 uWet;   // middle and radius of the seep, axes of the place
uniform vec4 uTint;
uniform vec4 uL2;
uniform vec3 uCast = vec3(1.);
uniform vec3 uBright;
uniform vec3 uDark;
uniform vec3 uTintA = vec3(1.);
uniform vec3 uTintB = vec3(1.);

instance uniform float uCastWithin = 1e9;   // casts into shadow maps up to this half width in m

varying vec3 vRel;
varying vec3 vN;
varying vec3 vG;
varying vec3 vL;     // axes of the place
#ifdef VCOL
varying vec3 vC;
#endif
varying vec3 vSun;   // from fragment() to light()

void vertex() {
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
	vN = mat3(MODEL_MATRIX) * NORMAL;
	vG = CUSTOM0.xyz;
	vL = VERTEX;
#ifdef VCOL
	vC = COLOR.rgb;
#endif
	if (IN_SHADOW_PASS && 1. / abs(PROJECTION_MATRIX[0][0]) > uCastWithin) VERTEX = vec3(0.);
}

// The map keeps x and y only
vec3 rockNormal(vec2 uv, vec2 gx, vec2 gy) {
	vec2 m = textureGrad(uNor, uv, gx, gy).xy * 2. - 1.;
	return vec3(m, sqrt(max(0., 1. - dot(m, m))));
}

void fragment() {
	vec3 V = normalize(-vRel), up = normalize(vRel - uPlanet.xyz), N = normalize(vN);
	float side = 1.;
#ifdef DOUBLE
	if (!FRONT_FACING) side = -1.;
	N *= side;
#endif
	float dist = length(vRel);
	vec3 Nv = N, t, m;
	vec4 orm = vec4(1., .95, 0., 1.);
	vec2 gx = dFdx(UV), gy = dFdy(UV);
#ifdef STRATA
	// Two shifted samples whose borders lie in flat lenses: layers run through, and no repetition shows
	float dv = vn3(vL * vec3(.11, .32, .11) + 7.) * 5., di = floor(dv), dw = smoothstep(.35, .65, dv - di);
	vec2 o0 = vec2(h12(vec2(di, 3.)), h12(vec2(di, 9.))), o1 = vec2(h12(vec2(di + 1., 3.)), h12(vec2(di + 1., 9.)));
	t = mix(textureGrad(uCol, UV + o0, gx, gy).rgb, textureGrad(uCol, UV + o1, gx, gy).rgb, dw) * uCl;
	m = mix(rockNormal(UV + o0, gx, gy), rockNormal(UV + o1, gx, gy), dw);
	{
		float wy = vL.y + 1.6 * vn3(vL * vec3(.05, .02, .05)) + .35 * vn3(vL * vec3(.4, .1, .4));
		float a = vn2(vec2(wy * uSt.y, 3.7)), b = vn2(vec2(wy * uSt.y * 4.3, 8.1)), c = vn3(vL * vec3(.16, .09, .16));
		t *= 1. + uSt.x * ((a - .5) * 1.1 + (b - .5) * .6 + (c - .5) * .5);
		t = mix(t, vec3(dot(t, vec3(.3333))) * vec3(1.06, .98, .92), uSt.x * .55 * smoothstep(.45, .75, 1. - a));
	}
#else
	t = texture(uCol, UV).rgb * uCl;
	m = rockNormal(UV, gx, gy);
#endif
#ifdef ORM
	orm = texture(uOrm, UV);
#endif
#ifdef VCOL
	t *= vC;
#endif
	{
		m.xy *= uR2.y;
		vec3 q0 = dFdx(vRel), q1 = dFdy(vRel);
		float hand = dot(cross(q0, q1), V) < 0. ? -1. : 1.;   // the picture may run upwards or downwards
		vec3 q1p = cross(q1, N), q0p = cross(N, q0), A = q1p * gx.x + q0p * gy.x, B = q1p * gx.y + q0p * gy.y;
		float d = max(dot(A, A), dot(B, B));
		if (d > 0.) {
			d = inversesqrt(d) * side * hand;
			N = normalize(A * m.x * d + B * m.y * d + N * max(m.z, .2));
		}
	}

	// Colour of the ground here, as the terrain has it
	const vec3 third = vec3(.3333);
	vec2 uv = vec2(atan(-up.z, up.x) / 6.28318530718 + .5, .5 - asin(clamp(up.y, -1., 1.)) / ECHO_PI);
	vec3 g = worldMapLod(uMap, uv, 0.).rgb * uMapGain;
	g = mix(g, uTint.rgb * (.6 + .4 * dot(g, third) / max(.02, dot(uTint.rgb, third))), uTint.a * sstep(6000., 60., dist));
	g *= brightness(clamp(vG.z, -1., 1.), uBright, uDark) * mix(uTintA, uTintB, .5);
	vec3 alb = mix(t * uR.z, g * (dot(t, third) / uR2.x * uR.z), uR.x);
	// Dust on top, a wedge of it at the foot
	float n2 = vn2(UV * 46.) * .6 + vn3(vL * 2.3) * .4, du = uR.y * smoothstep(.55, .95, dot(N, up) + (n2 - .5) * .6);
	float ft = sstep(uR.w, uR.w * .1, vG.x + (n2 - .5) * uR.w * .9);
	alb = mix(alb, g * (.8 + .4 * n2), clamp(max(du * .8, ft), 0., 1.));
	N = normalize(mix(N, up, ft * .5));
	alb *= uCast;
	alb = max(mix(vec3(dot(alb, vec3(.2126, .7152, .0722))), alb, uL2.w), 0.);

	float gn = dot(Nv, uSunDir), sh = gn > -.15 ? 1. : 0.;
	if (sh > 0.) sh *= farShadow(vRel + Nv * 2., up, 0.);
	sh *= smoothstep(-.09, 0., dot(up, uSunDir) + .045) * smoothstep(-.08, .06, gn);
	vec4 M = vec4(uSf.x, clamp(uSf.y * orm.g, .1, 1.), uSf.z * (1. - max(du, ft)), uR2.z);
	float ao = orm.r * vG.y * mix(.6, 1., smoothstep(0., .3, vG.x));
#ifdef SEEP
	{
		float w = sstep(1., .35, length(vL - uWet.xyz) / uWet.w);
		if (w > 0.) {
			w *= smoothstep(.5, .8, vn3(vL * vec3(6., 1.2, 6.)) * .55 + vn3(vL * vec3(21., 2.6, 21.)) * .45);
			M.y = mix(M.y, .58, w);
			M.z = mix(M.z, .24, w);
			alb *= 1. - .35 * w;
		}
	}
#endif
	vSun = surfBRDF(alb, N, V, uSunDir, M) * uSunColor * sh;
	vec3 am = uAmbSky * skyVis(N, up) + uAmbGround * (.09 + .55 * (.5 - .5 * dot(N, up)));
#ifdef VOLUME
	float vs;
	am = volAmb(vL, normalize(mix(Nv, N, .7)), am, vs);
#endif
	vec3 col = alb / ECHO_PI * am * ao * (1. + M.w * vec3(-.05, -.02, .17));
	for (int i = 0; i < 2; i++) {
		vec3 L, light = lampIrradiance(i, vRel, L);
		if (light.r + light.g + light.b > 0.) col += surfBRDF(alb, N, V, L, M) * light;
	}
	ALBEDO = vec3(0.);
	SPECULAR = 0.;
	ROUGHNESS = 1.;
	EMISSION = col;
}

void light() {
	if (LIGHT_IS_DIRECTIONAL) SPECULAR_LIGHT += vSun * ATTENUATION;
}
