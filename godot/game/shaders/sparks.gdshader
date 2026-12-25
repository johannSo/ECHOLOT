shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, fog_disabled, shadows_disabled;
// What glows at a prospector, in one call (V and F of src/render/sparks.ts). VERTEX.xy = corner of a square -1…1, VERTEX.z =
// kind: 0 glow, 1 piece of the beam, 2 spark. CUSTOM0 = numbers of the piece (core/Game/Sparks.Instances). All places are
// relative to the camera: that of the node does not matter.
#include "globals.gdshaderinc"
#include "noise.gdshaderinc"
#include "sstep.gdshaderinc"
uniform vec3 uP[3];           // glows
uniform vec4 uC[3];
uniform vec3 uS;
uniform vec3 uA;              // beam: from, to
uniform vec3 uE;
uniform vec4 uBeam;           // strength, time, charge, jammed
uniform vec3 uBC = vec3(1.);
uniform vec3 uO[3];           // bursts: place, age
uniform vec3 uAge = vec3(-1.);
uniform vec3 uUpA = vec3(0., 1., 0.);
uniform vec3 uSpark;
uniform float uGrav = 1.6;
uniform float uPix = .001;

varying vec2 vU;
varying vec4 vC;
varying vec2 vQ;

void vertex() {
	vec2 at = VERTEX.xy;
	float kind = VERTEX.z;
	vec4 a = CUSTOM0;
	mat3 view = mat3(VIEW_MATRIX);
	vU = at;
	vC = vec4(0.);
	vQ = vec2(kind, 0.);
	POSITION = vec4(2., 2., -1., 1.);
	if (kind < .5) {
		int i = int(a.x + .5);
		vec3 v = view * uP[i];
		if (uC[i].a > 0. && v.z <= -.05) {
			vC = uC[i];
			v.xy += at * uS[i];
			v.z += min(.12, -v.z * .5);
			POSITION = PROJECTION_MATRIX * vec4(v, 1.);
		}
	} else if (kind < 1.5) {
		if (uBeam.x > 0.) {
			vec3 from = view * uA, to = view * uE;
			float k = (a.x + at.y * .5 + .5) / 12.;
			vec3 p = mix(from, to, k);
			if (p.z > -.06) p.z = -.06;
			vec3 sd = normalize(cross(normalize(to - from), normalize(p)));
			p += sd * at.x * max(.020 + .012 * uBeam.z, uPix * 2.2 * -p.z);
			vU.y = k;
			vQ.y = length(uE - uA);
			vC = vec4(1.);
			POSITION = PROJECTION_MATRIX * vec4(p, 1.);
		}
	} else {
		int b = int(a.x + .5);
		float t = uAge[b], life = .25 + .95 * fract(a.y * 7.3 + a.z * 3.1);
		if (t >= 0. && t <= life) {
			float turn = a.y * 6.2831853, z = a.z * 2. - 1.;
			vec3 d = vec3(sqrt(max(0., 1. - z * z)) * vec2(cos(turn), sin(turn)), z);
			vec3 v = d * (.5 + 4.2 * a.w * a.w) * (.6 + .8 * fract(a.y * 31.7 + a.z * 17.)) + uUpA * (.4 + 1.4 * fract(a.y * 13.3));
			vec3 p = uO[b] + d * .05 * a.w + v * t - uUpA * (.5 * uGrav * t * t), speed = v - uUpA * uGrav * t;
			float len = .004 + .0085 * length(speed);
			vec3 q = view * p, u = normalize(view * speed + 1e-4), sd = normalize(cross(u, normalize(q)));
			q += u * at.y * len + sd * at.x * max(.0026, uPix * .9 * -q.z);
			float c = 1. - t / life;
			vC = vec4(mix(vec3(1., .20, .03), vec3(1., .66, .30), c * c * c) * uSpark, c);
			POSITION = PROJECTION_MATRIX * vec4(q, 1.);
		}
	}
}

void fragment() {
	float x = abs(vU.x);
	vec3 c;
	if (vQ.x < .5) {
		float r = length(vU);
		if (r > 1.) discard;
		c = vC.rgb * (pow(1. - r, 2.6) * .42 + pow(max(0., 1. - r * 3.), 2.) * 1.1) * vC.a;
	} else if (vQ.x < 1.5) {
		float m = vU.y * vQ.y, core = sstep(.30, .0, x), halo = pow(max(0., 1. - x), 2.5) * .22;
		float run = .72 + .28 * sin(m * 7. - uBeam.y * 26.) * sin(m * 2.3 - uBeam.y * 9.);
		float ends = sstep(0., .02, vU.y) * sstep(1., .96, vU.y);
		float br = uBeam.w > 0. ? step(.45, vn2(vec2(m * 3. + uBeam.y * 31., uBeam.y * 17.))) * sstep(1., .2, vU.y * 1.6) : 1.;
		c = mix(uBC, vec3(1.), core * .55) * (core + halo) * run * ends * br * uBeam.x * (1. + .8 * uBeam.z);
	} else {
		c = vC.rgb * (1. - x) * (1. - abs(vU.y)) * vC.a;
	}
	ALBEDO = c;
}
