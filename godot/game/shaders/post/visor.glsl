#[versions]
full = "#define FULL";
veil = "";

#[vertex]
#version 450
#include "triangle.glslinc"

#[fragment]
#version 450
#VERSION_DEFINES
// View out of the helmet (src/entities/visor.ts): blurred rim, fine scratches that only show against the light, mist from the
// breath, reflection of the inner rim, golden visor.
// FULL reads the picture, for the distortion at the rim and the blur in the mist. The other version only dims it and adds light.
#include "common.glslinc"
layout(location = 0) in vec2 vUv;
#ifdef FULL
layout(location = 0) out vec4 o;
layout(set = 0, binding = 1) uniform sampler2D uSrc;
#else
layout(location = 0, index = 0) out vec4 o;
layout(location = 0, index = 1) out vec4 oThrough;
#endif
layout(set = 0, binding = 2) uniform sampler2D uDepth;
layout(push_constant, std430) uniform Visor {
	vec4 uLag;      // how far the head lags behind, rim further down, mist
	vec4 uGold;     // golden visor 0…1, share of the sun that is visible, tan(fov / 2)
	vec4 uSunV;     // direction to the sun in view axes
	vec4 uSunLight;
	vec4 uSky;
	vec4 uGround;
};

float h12(vec2 p) { vec3 q = fract(vec3(p.xyx) * .1031); q += dot(q, q.yzx + 33.33); return fract((q.x + q.y) * q.z); }
float vn2(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3. - 2. * f);
	return mix(mix(h12(i), h12(i + vec2(1, 0)), f.x), mix(h12(i + vec2(0, 1)), h12(i + vec2(1, 1)), f.x), f.y);
}
float seg(vec2 p, float ang, float len, float w) {
	vec2 d = vec2(cos(ang), sin(ang));
	return 1. - smoothstep(0., w, length(p - d * clamp(dot(p, d), -len, len)));
}
// Scratches only shine across the direction of the sun: that makes arcs around it.
float scratch(vec2 q, vec2 s, float sc, float w) {
	vec2 g = q * sc, i = floor(g), f = fract(g) - .5;
	float h = h12(i + 3.7), h2 = h12(i + 91.3);
	if (h2 > .34) return 0.;
	float a = h * 6.2832;
	vec2 c = (vec2(h12(i + 11.), h12(i + 23.)) - .5) * .4, r = normalize(q - s + 1e-4);
	return seg(f - c, a, .12 + .2 * h2, w) * pow(abs(dot(r, vec2(-sin(a), cos(a)))), 14.) * (.35 + h);
}

// The picture c so far is source * through + added.
vec3 through = vec3(1.), added = vec3(0.);
void cover(vec3 c, float k) { through *= 1. - k; added = mix(added, c, k); }

void main() {
	float asp = uSizes.x / uSizes.y;
	// Upwards is positive here, as in the browser version.
	vec2 n = vec2(vUv.x - .5, .5 - vUv.y) * 2. * vec2(asp, 1.), q = n + uLag.xy * vec2(-1., 1.) * 1.6, e = vec2(asp * 1.045 + .03, 1.12);
	vec2 k = abs((q - vec2(0., .045 + uLag.z)) / e);
	float d = pow(pow(k.x, 3.4) + pow(k.y, 3.4), 1. / 3.4) - 1.;   // below 0 = pane
	vec3 rd = normalize(vec3(n * uGold.z, -1.)), sun = uSunLight.rgb, sky = uSky.rgb, ground = uGround.rgb;
	float cs = dot(rd, uSunV.xyz), ang = acos(clamp(cs, -1., 1.)), front = smoothstep(-.15, .35, -uSunV.z) * uGold.y;
	vec2 sp = uSunV.xy / max(.05, -uSunV.z) / uGold.z;
	vec2 su = vec2(sp.x / asp, -sp.y) * .5 + .5;
	if (front > 0. && uSunV.z < 0. && all(lessThan(abs(su - .5), vec2(.5)))) {
		float open = 0.;
		for (int i = 0; i < 5; i++) {
			float a = float(i) * 2.4;
			open += textureLod(uDepth, su + vec2(cos(a) / asp, -sin(a)) * .0016 * float(i), 0.).r <= 1e-9 ? .2 : 0.;
		}
		front *= open;
	}

	float edge = smoothstep(-.22, 0., d);
#ifdef FULL
	vec3 c = textureLod(uSrc, vUv, 0.).rgb;
	if (edge > 0.) c = mix(c, textureLod(uSrc, vUv - (vUv - .5) * edge * edge * .018, 0.).rgb, .85);
#endif
	// Mist below and at the sides, follows the breath
	float low = smoothstep(.45, 1.2, -q.y + abs(q.x) * .12 / asp) * smoothstep(-.42, -.02, d + .08 * vn2(q * 3.));
	float fog = clamp(uLag.w * low * (.75 + .5 * vn2(q * 3. + 7.)), 0., .7);
	if (fog > .003) {
		vec3 lit = (ground + sky) * .10 + sun * front * (.003 + .03 * pow(max(cs, 0.), 6.));
#ifdef FULL
		vec3 b = vec3(0.);
		for (int i = 0; i < 6; i++) {
			float a = float(i) * 1.047 + h12(gl_FragCoord.xy) * 6.28;
			b += textureLod(uSrc, vUv + vec2(cos(a), sin(a)) / uSizes.xy * (5. + 16. * h12(gl_FragCoord.yx + float(i))), 0.).rgb;
		}
		c = mix(c, b / 6. * .86, fog);
#else
		through *= 1. - .14 * fog;
#endif
		added = lit * .5 * fog;
	}
	// Veil of dust and scratches against the light
	float veil = exp(-ang * 4.2) * .0042 + exp(-ang * 1.4) * .00022;
	const mat2 M = mat2(.8, -.6, .6, .8);
	if (front > 0.) {
		float dust = .72 + .42 * vn2(q * 2.3 + 4.) * vn2(q * 31.) + .25 * vn2(q * 7.);
		float s = scratch(q, sp, 5., .012) + .7 * scratch(q + 3.1, sp + 3.1, 11., .02) + .6 * scratch(q * M + 9., sp * M + 9., 7.3, .012);
		added += sun * front * (veil * dust + s * (.020 * exp(-ang * 3.6) + .00022));
	}
	// The golden visor comes down from above; its edge has a thin reflection.
	if (uGold.x > 0.) {
		float yE = mix(1.35, -1.5, uGold.x) + .10 * q.x * q.x / (asp * asp), g = smoothstep(-.012, .012, q.y - yE);
		vec3 tint = mix(vec3(1.), vec3(.36, .285, .165), g);
		through *= tint;
		added = added * tint + vec3(1., .72, .34) * (ground + sky) * (.02 * exp(-abs(q.y - yE) * 90.) + .0035 * g * (.4 + edge));
	}
	// The inner rim mirrored in the pane
	vec3 amb = mix(ground, sky, .5 + .5 * clamp(q.y, -1., 1.));
	added += amb * .010 * exp(-abs(d + .085) * 70.) * smoothstep(-.9, .9, q.y * .4 + abs(q.x) / asp);
	// Rim: seal, then a bright inner ring; a few cm before the eye, so it is blurred
	float rim = smoothstep(-.016, .020, d);
	if (rim > 0.) {
		vec2 nd = normalize(q / e / e);
		float side = dot(nd, normalize(uSunV.xy + 1e-4)), seal = 1. - smoothstep(.034, .052, d);
		vec3 L = amb * .32 + sun * uGold.y * (.010 + .028 * smoothstep(-.1, 1., -side) * smoothstep(-.5, .6, -uSunV.z));
		vec3 al = mix(vec3(.30, .295, .28) * (.8 + .35 * vn2(q * 26.)), vec3(.030, .031, .034), seal);
		float ridge = exp(-pow((d - .062) * 70., 2.)) * .7 - exp(-pow((d - .048) * 90., 2.)) * .6;
		cover(al * L * (1. + ridge) * exp(-max(0., d - .05) * 5.5) + L * .035 * exp(-pow((d - .012) * 95., 2.)), rim);
	}
#ifdef FULL
	o = vec4(max(c * through + added, 0.), 1.);
#else
	o = vec4(added, 0.);
	oThrough = vec4(through, 1.);
#endif
}
