// V and F of src/render/rings.ts: rings as a plane. Optical depth by radius from a profile, light scattered once on both
// sides, shadow and light of the planet, and structure down to single clumps while flying through.
// SOLID: only the dense parts, which write depth. Otherwise only the thin ones.
#include "noise.gdshaderinc"
#include "sstep.gdshaderinc"
#include "behind_air.gdshaderinc"
#include "turned.gdshaderinc"
uniform vec3 uCamB;     // camera in the axes of the planet
uniform vec3 uSunB;
uniform vec3 uE;        // sunlight at the planet
uniform vec3 uCol;      // colour of the planet
uniform vec4 uTurn;     // axes of the planet to scene axes, a quaternion
uniform vec2 uR01;      // inner and outer edge
uniform float uRc;      // distance of the camera from the axis
uniform float uRad;
uniform float uFl;      // 1 - flattening
uniform float uN;       // points of the profile
uniform float uDust;
uniform float uArcs;    // 1: arcs of Neptune
uniform vec4 uAirBall;  // ball of air the haze belongs to: centre relative to the camera in the axes of the planet, radius (0 = none)
uniform sampler2D uProf : hint_default_black, filter_linear_mipmap, repeat_disable;   // albedo, optical depth
varying vec3 vP;        // relative to the camera

const float PI_ = 3.14159265;

void vertex() {
	float r = VERTEX.x > .5 ? uR01.y * 1.0003 : uR01.x * .9997;
	vP = vec3(VERTEX.y * r, 0., VERTEX.z * r) - uCamB;
	POSITION = PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * turned(uTurn, vP), 1.);
}

float hg(float c, float g) {
	float q = 1. + g * g - 2. * g * c;
	return (1. - g * g) / (4. * PI_ * q * sqrt(q));
}
float n1(float x) {
	float i = floor(x), f = x - i;
	f = f * f * (3. - 2. * f);
	return mix(h12(vec2(i, 3.1)), h12(vec2(i + 1., 3.1)), f) - .5;
}
// The ray reaches the ball of air before it reaches the ring at distance t
bool airInFront(vec3 rd, float t) {
	if (uAirBall.w <= 0.) return false;
	float b = dot(uAirBall.xyz, rd);
	vec3 across = uAirBall.xyz - rd * b;
	float h2 = uAirBall.w * uAirBall.w - dot(across, across);
	if (h2 <= 0.) return false;
	float h = sqrt(h2);
	return b + h > 0. && b - h < t;
}

void fragment() {
	vec3 rd = normalize(vP);
	float t = length(vP);
	if (abs(uCamB.y) > 1.) {
		float exact = -uCamB.y / rd.y;
		if (exact > 0.) t = exact;
	}
	// Radius relative to the one of the camera, which keeps it exact
	vec2 c = uCamB.xz, h = rd.xz * t;
	float dr2 = 2. * dot(c, h) + dot(h, h), r = sqrt(max(1., uRc * uRc + dr2)), dr = dr2 / (uRc + r);
	r = uRc + dr;
	float km = r * 1e-3, fw = max(fwidth(km), 1e-6) * .75;
	if (r < uR01.x || r > uR01.y) discard;
	float u = (r - uR01.x) / (uR01.y - uR01.x), tx = (uR01.y - uR01.x) * 1e-3 / uN, lod = max(0., log2(fw / tx));
	vec4 P = textureLod(uProf, vec2(u, .5), lod);
	float tau = max(P.a, 0.);
	vec3 alb = P.rgb;
	// Radial structure finer than the profile (density waves, ringlets)
	float a = 0.;
	{
		float f = .09;
		for (int i = 0; i < 7; i++) {
			float w = sstep(.6, .12, fw * f);
			if (w > 0.) a += w * n1(km * f + float(i) * 17.3) * (i < 3 ? .62 : .5);
			f *= 3.1;
		}
	}
	float amp = .55 * smoothstep(.004, .12, tau);
	tau *= exp(a * amp * 1.5);
	alb *= 1. + a * .16;
	// Close up: clumps held by their own gravity (stretched aslant), then rubble
	vec2 pw = c + h;
	float close = sstep(3e5, 2e4, t);
	if (close > 0.) {
		vec2 er = normalize(pw), et = vec2(-er.y, er.x);
		float lat = dot(h, et);
		vec2 q = vec2(dr + uRc - floor(uRc / 1e4) * 1e4, lat);
		q = vec2(q.x * .94 + q.y * .34, q.y * .94 - q.x * .34);
		float fq = max(fwidth(q.x), fwidth(q.y)), k = 0., s = 1. / 2600.;
		for (int i = 0; i < 6; i++) {
			float w = sstep(.7, .15, fq * s);
			if (w > 0.) k += w * (vn2(vec2(q.x * s, q.y * s * .22) + float(i) * 9.1) - .5) * .62;
			s *= 3.4;
		}
		float cw = close * smoothstep(.02, .4, tau);
		tau *= exp(k * 4.2 * cw);
		alb *= clamp(1. + k * 1.5 * cw, .25, 1.9);
	}
	if (uArcs > 0. && km > 62800. && km < 63050.) {
		float an = atan(-pw.y, pw.x);
		tau *= 1. + 9. * smoothstep(.62, .8, vn2(vec2(an * 2.2 + 3., 1.))) * step(0., an) * step(an, .75);
	}
	float mu = max(abs(rd.y), 2e-4), m0 = max(abs(uSunB.y), 6e-4), ca = dot(-rd, uSunB);   // ca: cosine of the phase angle
	bool lit = uCamB.y * uSunB.y > 0.;
	float al = acos(clamp(ca, -1., 1.));
	// Blocks scatter back (brighter in opposition), dust forwards
	float pb = (8. / (3. * PI_)) * (sin(al) + (PI_ - al) * cos(al)) * (1. + .55 * exp(-al * 22.)) * .95;
	float dustf = clamp(uDust + (1. - smoothstep(0., .03, tau)) * .55 + .07, 0., 1.), pd = 4. * PI_ * (hg(-ca, .86) * .62 + hg(-ca, .35) * .30);
	float ph = mix(pb, pd, dustf);
	// Shadow of the planet (an ellipsoid) with its half shadow
	vec3 X = vec3(pw.x, 0., pw.y), Xs = vec3(X.x, X.y / uFl, X.z) / uRad, Ls = vec3(uSunB.x, uSunB.y / uFl, uSunB.z);
	float ll = dot(Ls, Ls), bb = dot(Xs, Ls), shd = 1.;
	if (bb < 0.) {
		float d2 = dot(Xs, Xs) - bb * bb / ll, pen = .0006 - bb * .00049;
		shd = smoothstep(1. - pen, 1. + pen, sqrt(max(d2, 0.)));
	}
	float tv = tau / mu, ts = tau / m0;
	float S = lit ? (m0 / (m0 + mu)) * (1. - exp(-tv - ts)) : (abs(mu - m0) < .002 * m0 ? ts * exp(-ts) : m0 / (mu - m0) * (exp(-tv) - exp(-ts)));
	// Light scattered several times in dense rings (also the back of the B ring stays a little bright)
	float ms = lit ? .16 * (1. - exp(-tau * 1.5)) : .10 * exp(-tau * .9) * (1. - exp(-tau * 2.));
	vec3 I = alb * uE / PI_ * shd * (ph * max(S, 0.) * .25 + ms * m0 / (m0 + .35));
	// The lit planet brightens its shadow on the rings
	float hp = .5 + .5 * dot(normalize(X), uSunB), sa = (uRad * uRad) / (r * r);
	I += alb * uCol * uE / PI_ * sa * .16 * hp * hp * (1. - exp(-tv)) * (lit ? 1. : .45);
	float A = 1. - exp(-tv);
#ifdef SOLID
	if (A < .62) discard;
	// In the browser version the dense parts write their depth first, so only air in front of them counts.
	if (airInFront(rd, t)) I = coverBehindAir(I, A, SCREEN_UV);
#else
	if (A >= .62) discard;
	if (A < 1e-7 && max(I.r, I.g) < uE.r * 1e-8) discard;
	I = coverBehindAir(I, A, SCREEN_UV);
#endif
	ALBEDO = I;
	ALPHA = A;
}
