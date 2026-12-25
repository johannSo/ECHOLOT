// Living tissue (src/entities/creatures/flesh.ts): a thin volume that scatters light. Render/Creatures/FleshMaterial.cs
// makes the materials. A shader includes this file, writes its vertex() and
//     void crPaint(inout CrSurface s, vec3 view)       both in the axes of the camera
// which changes the surface, and then includes flesh_body.gdshaderinc. Defines: CR_F0 = share mirrored at a right angle (in
// water .004, in air .035), CR_ROUGHNESS, CR_SOLID = not transparent, CR_CLOUDS = stands in clouds (cloud_haze.gdshaderinc),
// CR_WATER = swims in the lake below the ice (water.gdshaderinc: six lights, extinction), CR_GLOW = has
//     vec3 crGlow(CrSurface s, vec3 view)          light of its own there, whatever the cover
// The render mode is blend_premul_alpha: colours are multiplied by the cover, highlights stay as bright as they are.
#define STD_LIGHT_ONLY
#include "standard.gdshaderinc"
#ifdef CR_CLOUDS
#include "cloud_haze.gdshaderinc"
#endif
#ifdef CR_WATER
#include "noise.gdshaderinc"
#include "water.gdshaderinc"
#endif

uniform vec3 uCrExtinction = vec3(0.);   // water or haze per metre, and the light it adds; zero = off
uniform vec3 uCrInscatter = vec3(0.);
uniform float uCrAmbient = 1.;           // light from the surroundings, as a share of what the scene has (dimEnv in sites/common.ts)

float crH1(float n) { return fract(sin(n * 127.1) * 43758.5453); }
float crH2(vec2 p) { vec3 q = fract(vec3(p.xyx) * .1031); q += dot(q, q.yzx + 33.33); return fract((q.x + q.y) * q.z); }
float crN2(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3. - 2. * f);
	return mix(mix(crH2(i), crH2(i + vec2(1, 0)), f.x), mix(crH2(i + vec2(0, 1)), crH2(i + vec2(1, 1)), f.x), f.y);
}
float crFbm(vec2 p) {
	float a = .5, s = 0.;
	for (int i = 0; i < 4; i++) {
		s += a * crN2(p);
		p = mat2(vec2(1.6, 1.2), vec2(-1.2, 1.6)) * p + 3.1;
		a *= .5;
	}
	return s;
}

struct CrSurface {
	vec3 colour;     // diffuseColor.rgb
	float cover;     // diffuseColor.a: denser towards the outline, where the way through is longer
	vec3 normal;
	vec3 smoothed;   // the normal of the mesh, to be left as it is
	float nv;        // |normal · view|
	float roughness;
	vec3 emissive;
	float thin;      // light that passes from behind, 0…1, in the colour of through
	float volume;    // 0 = like a surface, 1 = scatters evenly
	vec3 through;
	float wrap;
	float forward;
	vec3 inner;      // colour and outward normal of a lit wall seen through the skin, such as the far side of a balloon
	vec3 innerN;
	float spec;      // cover of highlights (thin threads)
	float ambSpec;   // mirrored surroundings; 0 if the shader brings its own
};

// For light(), written in fragment(): the numbers above, cover and haze already in the colours
varying vec4 vCrColour;    // w = thin
varying vec4 vCrThrough;   // w = volume
varying vec4 vCrInner;     // w = wrap
varying vec4 vCrInnerN;    // w = forward
varying vec3 vCrSpec;

// RE_Direct_Flesh. L = direction to the light, N, V, L in the same axes; irradiance perpendicular to L.
vec3 crLight(vec3 N, vec3 V, vec3 L, float roughness, vec3 irradiance, vec4 colour, vec4 through, vec4 inner, vec4 innerN, vec3 spec) {
	float thin = colour.w, volume = through.w, wrap = inner.w, forward = innerN.w, nl = dot(N, L);
	float front = clamp((nl + wrap) / (1. + wrap), 0., 1.);
	front *= mix(front, 1., volume);
	front = mix(front, .55, volume * .7);
	float back = clamp((wrap - nl) / (1. + wrap), 0., 1.) * thin;
	float fs = stdPow5(clamp(dot(V, -L), 0., 1.)) * forward * thin * 2.5;
	vec3 e = colour.rgb * (vec3(front) + through.rgb * (back + fs)) + inner.rgb * clamp((dot(innerN.xyz, L) + .2) / 1.2, 0., 1.);
	e /= ECHO_PI;
	nl = clamp(nl, 0., 1.);
	if (nl > 0.) {
		vec3 H = normalize(L + V);
		float nv = clamp(dot(N, V), 0., 1.), nh = clamp(dot(N, H), 0., 1.), a = roughness * roughness, a2 = a * a;
		float g = nl * sqrt(a2 + (1. - a2) * nv * nv) + nv * sqrt(a2 + (1. - a2) * nl * nl), d = nh * nh * (a2 - 1.) + 1.;
		float mirrored = CR_F0 + (1. - CR_F0) * stdPow5(1. - clamp(dot(V, H), 0., 1.));
		e += spec * (nl * mirrored * (.5 / max(g, 1e-6)) * (a2 / (ECHO_PI * d * d)));
	}
	return e * irradiance;
}

CrSurface crSurface(vec3 normal, vec3 view) {
	CrSurface s;
	s.colour = vec3(1.);
	s.cover = 1.;
	s.normal = s.smoothed = dot(normal, view) < 0. ? -normal : normal;
	s.nv = clamp(abs(dot(normal, view)), .02, 1.);
	s.roughness = CR_ROUGHNESS;
	s.emissive = vec3(0.);
	s.thin = s.volume = .3;
	s.through = vec3(1.);
	s.wrap = .35;
	s.forward = .6;
	s.inner = s.innerN = vec3(0.);
	s.spec = s.ambSpec = 1.;
	return s;
}
