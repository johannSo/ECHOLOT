shader_type spatial;
render_mode blend_mul, cull_disabled, depth_draw_never, fog_disabled, ambient_light_disabled;
// Where the ship stood: shade below the hull, plates sunk into the ground, trace of the blast. Port of src/entities/ship/ground.ts.
// A net that follows the ground and multiplies it. The factor is the ratio between the light with and without the ship, so it
// needs the shadow of the sun: fragment() gives the ratio in the shade, light() adds what the sun changes.
#include "globals.gdshaderinc"
#include "noise.gdshaderinc"

uniform vec3 uEast;      // axes of the net
uniform vec3 uSouth;
uniform vec4 uFeet0;     // x, z, 0, radius in the axes of the ship
uniform vec4 uFeet1;
uniform vec4 uFeet2;
uniform vec4 uFeet3;
uniform vec2 uAxis = vec2(0., 1.);   // where the bow points, in the net
uniform vec3 uMark;      // ship is here, strength of the trace, how soft the ground is
uniform vec3 uScour = vec3(1.2);
uniform float uSeed = 3.7;

const float RADIUS = 30.;

varying vec3 vRel;
varying vec2 vAt;
varying vec3 vFacing;
varying vec3 vShade;     // factor with nothing but light from around
varying vec3 vTrace;     // colour of the trace
varying vec3 vAround;    // light from around without the ship, and with it
varying vec3 vAroundShip;
varying vec2 vSun;       // cosine to the sun without and with prints

float hullDistance(vec2 p, vec2 b) {
	vec2 q = abs(p) - b;
	return length(max(q, 0.)) + min(max(q.x, q.y), 0.);
}

void vertex() {
	vAt = UV;
	vFacing = NORMAL;
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz;
	// Slightly in front of the ground, more with the distance. Depth is near / z.
	float d = length(vRel);
	POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(vRel, 1.);
	POSITION.z *= d / (d - min(d * .4, .02 + .004 * d));
}

void fragment() {
	float r = length(vAt), a = atan(vAt.y, vAt.x);
	vec3 N = normalize(vFacing);
	vec2 across = vec2(-uAxis.y, uAxis.x), s = vec2(dot(vAt, across), dot(vAt, uAxis));
	float hull = hullDistance(s - vec2(0., .4), vec2(1.6, 7.6));
	float open = 1. - uMark.x * (.62 * (1. - smoothstep(-2.4, 3.4, hull)));

	float dent = 0.;
	vec3 bent = N;
	for (int i = 0; i < 4; i++) {
		vec4 foot = i == 0 ? uFeet0 : i == 1 ? uFeet1 : i == 2 ? uFeet2 : uFeet3;
		vec2 d = s - foot.xy;
		float l = length(d), R = foot.w;
		if (l > R + 3.) continue;
		float rough = vn2(d * 9. + uSeed + float(i) * 7.) * .10;
		open *= 1. - uMark.x * (.60 * exp(-pow(max(l - R * .75, 0.) / .26, 1.2)));
		float q = l - R - rough * .6;
		float inside = max(q, 0.) / .10;
		dent += uMark.z * exp(-inside * inside);
		if (q > -.16 && q < .42) {
			vec2 out2 = d / max(l, .01);
			float x = (q - .10) / .085, slope = x * exp(-x * x * .75) * uMark.z * .85;
			vec2 w = out2.y * uAxis + out2.x * across;
			bent = normalize(bent + (uEast * w.x + uSouth * w.y) * slope * (.6 + .8 * vn2(d * 23.)));
		}
	}

	// Trace of the blast: fine dust is gone, coarser and brighter stays; rays fray outwards
	vec3 m = vec3(1.);
	if (uMark.y > .001) {
		float rays = vn2(vec2(a * 7. + uSeed, r * .10 + 3.)) * .55 + vn2(vec2(a * 23. + uSeed * 2., r * .23)) * .45;
		float fine = vn2(vec2(a * 61., r * .55 + uSeed));
		float reach = 1. - smoothstep(3.5, 27., r + (rays - .5) * 17.), core = 1. - smoothstep(1.2, 6.8, r + (rays - .5) * 3.5);
		float trace = uMark.y * reach * (.25 + .75 * smoothstep(.30, .72, rays * .75 + fine * .25)) * (1. - smoothstep(RADIUS * .6, RADIUS, r));
		m = mix(vec3(1.), uScour, trace) * mix(1., .80 + .14 * fine, uMark.y * core * .85);
	}

	float up = .5 + .5 * dot(N, uUp), toSun = max(dot(N, uSunDir), 0.);
	vec3 around = uAmbSky * up + uAmbGround * (1. - up) * .6 + uSunColor * toSun * .012, aroundShip = around * open;
	for (int i = 0; i < 2; i++) {
		vec3 L;
		vec3 light = lampIrradiance(i, vRel, L) / ECHO_PI;
		around += light * max(dot(N, L), 0.);
		aroundShip += light * max(dot(bent, L), 0.);
	}
	vTrace = m;
	vAround = around;
	vAroundShip = aroundShip;
	vSun = vec2(toSun, max(dot(bent, uSunDir), 0.) * mix(1., .8, min(1., dent * .6)));
	vShade = m * clamp((aroundShip + 1e-7) / (around + 1e-7), 0., 1.7);
	ALBEDO = vec3(0.);
	SPECULAR = 0.;
	EMISSION = vShade;
}

void light() {
	if (LIGHT_IS_DIRECTIONAL && vSun.x > 0.) {
		vec3 sun = uSunColor * ATTENUATION / ECHO_PI;
		SPECULAR_LIGHT += vTrace * clamp((sun * vSun.y + vAroundShip + 1e-7) / (sun * vSun.x + vAround + 1e-7), 0., 1.7) - vShade;
	}
}
