// SURF_GLSL and FARSH_GLSL of src/render/terrain.ts: how all grounds and rocks reflect light, and the shadows of distant mountains.
// Include it in every material that lies on the ground. Everything here works in scene axes with the camera at 0.
#include "globals.gdshaderinc"

// Shadow height maps in three steps around the camera, written by Render/Terrain (core/World/FarShadows).
global uniform sampler2DArray uShTex : filter_linear, repeat_disable;   // height of the shadow edge, distance to what casts it
global uniform vec4 uShO0;   // centre, R / half edge; 0 = no map
global uniform vec4 uShO1;
global uniform vec4 uShO2;
global uniform vec3 uShE0;   // axes: east, north, up
global uniform vec3 uShE1;
global uniform vec3 uShE2;
global uniform vec3 uShN0;
global uniform vec3 uShN1;
global uniform vec3 uShN2;
global uniform vec3 uShU0;
global uniform vec3 uShU1;
global uniform vec3 uShU2;
global uniform float uSunAng;   // radius of the sun's disc in rad

// Like smoothstep, but also defined for falling edges (a > b), which the browser version uses a lot.
float sstep(float a, float b, float x) {
	float t = clamp((x - a) / (b - a), 0., 1.);
	return t * t * (3. - 2. * t);
}

void farMap(int k, vec4 o, vec3 east, vec3 north, vec3 top, vec3 rel, vec3 up, float lod, inout float s, inout float w) {
	if (o.w <= 0. || w <= .01) return;
	vec2 q = vec2(dot(up, east), dot(up, north)) * o.w;
	float edge = max(abs(q.x), abs(q.y));
	if (edge > .96 || dot(up, top) < .2) return;
	vec2 t = textureLod(uShTex, vec3(q * .5 + .5, float(k)), 0.).rg;
	float z = dot(rel - o.xyz, top);
	float tol = .3 + lod + uPlanet.w / o.w * (2. * .05 / 384.);
	float b = t.g * uSunAng + .5 * tol;
	float v = smoothstep(-b, b, z - t.r + tol);
	float a = sstep(.96, k == 2 ? .75 : .5, edge);
	s -= w * a * (1. - v);
	w *= 1. - a;
}

// Share of the sun left by mountains at rel; fp = size of the pixel on the ground in m.
float farShadow(vec3 rel, vec3 up, float fp) {
	float s = 1., w = 1., lod = length(rel) * .0016 + fp * .1;   // the distant mesh is not exact
	farMap(0, uShO0, uShE0, uShN0, uShU0, rel, up, lod, s, w);
	farMap(1, uShO1, uShE1, uShN1, uShU1, rel, up, lod, s, w);
	farMap(2, uShO2, uShE2, uShN2, uShU2, rel, up, lod, s, w);
	return s;
}

// Reflection of all grounds and rocks, with the cosine. M = share of moon dust, roughness, gloss, scattering in ice.
vec3 surfBRDF(vec3 alb, vec3 N, vec3 V, vec3 L, vec4 M) {
	// Soft terminator: unevenness below the size of a pixel, otherwise low light flickers.
	float NoL = dot(N, L);
	float nl = max(.5 * (NoL + sqrt(NoL * NoL + .010)) - .006, 0.) * smoothstep(-.24, .02, NoL);
	float nv = max(dot(N, V), .03);
	float g = acos(clamp(dot(L, V), -1., 1.));
	float opp = 1. + .75 / (1. + tan(min(g, 3.) * .5) / .07);                     // shadow hiding (Hapke B0, h)
	float ls = 2. * nl / (nl + nv) * .62 * opp * mix(1., .62, smoothstep(0., 2.4, g));   // Lommel-Seeliger, falling with the phase
	vec3 df = vec3(mix(nl, ls, M.x));
	if (M.w > 0.) {
		float w = max(0., (NoL + .32) / 1.32);
		df = mix(df, w * w * vec3(.80, .90, 1.) + nl * .12, M.w);
	}
	vec3 H = normalize(L + V);
	float nh = max(dot(N, H), 0.), a2 = M.y * M.y;
	a2 *= a2;
	float d = nh * nh * (a2 - 1.) + 1.;
	float D = a2 / (ECHO_PI * d * d);
	float k = M.y * .5 + .1;
	float G = 1. / ((nl * (1. - k) + k) * (nv * (1. - k) + k) * 4.);
	float F = .04 + .96 * pow(1. - max(dot(H, V), 0.), 5.);
	return alb / ECHO_PI * df + vec3(min(nl * D * G * F * M.z, 8.));
}

// Light from the sky on a slope: even, or with planetshine from the direction of the planet (a wide source with a soft edge).
float skyVis(vec3 N, vec3 up) {
	float h = .5 + .5 * dot(N, up);
	if (uShine.w <= .01) return h;
	float x = dot(N, uShine.xyz) + .16, a = .5 * (x + sqrt(x * x + .05)) / 1.2, b = max(.16, (dot(up, uShine.xyz) + .22) / 1.22);
	return mix(h, .18 + .82 * min(a / b, 2.6), uShine.w);
}

// Colour factor of the brightness channel a (-1…1) of the height function.
vec3 brightness(float a, vec3 hi, vec3 lo) { return a > 0. ? mix(vec3(1.), hi, a) : mix(vec3(1.), lo, -a); }
