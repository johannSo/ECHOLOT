// FRAG of src/render/gas.ts: a world of clouds from outside. The map gives colours and large eddies, a field of tiles the fine
// structure that belongs to them. RINGS: shadow and light of Saturn's rings. UVPAT: pattern of Venus in ultraviolet.
// CIRRUS: bands and white clouds of Neptune.
#include "globe.gdshaderinc"
#include "sstep.gdshaderinc"
#include "gas_field.gdshaderinc"
uniform sampler2D uMap : source_color, hint_default_black, filter_linear_mipmap_anisotropic, repeat_enable;
uniform float uMinK;
uniform float uRelief;
uniform float uNight;
uniform float uSat;
uniform float uAir;       // thin blue air above the clouds; near by the stage of the air takes over
uniform vec3 uRayT;
uniform vec3 uGain;
uniform vec3 uLo;
uniform vec3 uHi;
uniform vec4 uMoon0;       // moons in the axes of the body, radius (0 = none)
uniform vec4 uMoon1;
uniform vec4 uMoon2;
uniform vec4 uMoon3;
#ifdef RINGS
uniform sampler2D uProf : hint_default_black, filter_linear_mipmap, repeat_disable;
uniform vec2 uR01 = vec2(1., 2.);
#endif
#ifdef UVPAT
uniform sampler2D uUvp : hint_default_black, filter_linear_mipmap_anisotropic, repeat_enable;
uniform float uUvk = 0.;
#endif

const vec3 LW = vec3(.2126, .7152, .0722);
// Derivatives of the map; blur of the threads of the flow close up
struct Grad { vec2 dx; vec2 dy; float blur; };

void vertex() {
	vec3 dir, rel;
	POSITION = PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * globeVertex(VERTEX, dir, rel), 1.);
	vD = dir;
	vPb = rel;
}

float sq(float x) { return x * x; }
vec4 tq(Grad g, int i, vec2 q) {
	vec2 k = vec2(uTN[i], .5 * uTN[i] * uTA[i]), gx = g.dx * k, gy = g.dy * k;
	if (i > 0 && g.blur > 0.) {
		gx = vec2(max(length(gx), g.blur), 0.);
		gy = vec2(0., max(length(gy), g.blur));
	}
	return textureGrad(uTurb, q, gx, gy);
}
// A blurred level of the map. The sampler repeats in both directions, so keep the poles apart.
vec3 mapLod(vec2 uv, float lod) {
	float edge = .5 * exp2(ceil(lod)) / float(textureSize(uMap, 0).y);
	return textureLod(uMap, vec2(uv.x, clamp(uv.y, edge, 1. - edge)), lod).rgb;
}

void fragment() {
	vec3 d = normalize(vD), N = normalize(vec3(d.x, d.y / uFl, d.z)), V = -normalize(vPb), L = uSunB;
	vec2 uv = eqUv(d);
	Grad g;
	g.dx = eqD(dFdx(uv));
	g.dy = eqD(dFdy(uv));
	float nv = dot(N, V), rq = nv * abs(nv), rim = rimOf(rq, fwidth(rq)), mu = max(nv, .03), m0 = dot(N, L);
	vec3 E0 = normalize(vec3(d.z, 0., -d.x) + vec3(1e-7, 0., 0.)), Nn = cross(N, E0);
	vec2 lt = vec2(dot(L, E0), dot(L, Nn)), ls = normalize(lt + 1e-5);
	// Swirled lookup of the map: breaks the blur of the enlarged map along the flow.
	vec3 soft = mapLod(uv, 5.);
	float Lm = dot(soft, vec3(.3, .5, .2));
	vec2 sh = gasShift(uv, Lm * 2.);
	float pole = smoothstep(.90, .975, abs(d.y)), fp = max(length(g.dx), length(g.dy) * .5);
	// Fine structure only once it is larger than a few pixels
	vec3 w = uAmp * (1. - pole) * vec3(1., mix(.5, 1., sstep(.03, .004, fp * uTN.y)), mix(.18, 1., sstep(.022, .0025, fp * uTN.z)));
	float nk = sstep(.012, .002, fp * uTN.z);
	g.blur = .014 * nk;
	vec2 q0 = gasQ(0, uv, sh);
	vec4 A = tq(g, 0, q0);
	vec2 q1 = gasQ(1, uv, sh) + (A.rg - .5) * .22;
	vec4 B = tq(g, 1, q1);
	vec2 q2 = gasQ(2, uv, sh) + (B.rg - .5) * .35;
	vec4 C = tq(g, 2, q2);
	vec2 wob = (A.gr - .5) * .9 + (B.gr - .5) * .7 + (C.gr - .5) * .45;
	vec3 m = textureGrad(uMap, uv + wob * vec2(1. / 8192., 1. / 4096.) * 1.5 * (1. - pole), g.dx, g.dy).rgb, m2 = mapLod(uv, 2.5);
	{   // Much enlarged: hue from the smooth map (compressed blocks would flip between pink and green), drawing only from the brightness
		float mg = sstep(2.2 / 8192., .35 / 8192., fp);
		vec3 mc = mapLod(uv + wob * .0012, 4.2);
		m = mix(m, mc * clamp(dot(m, LW) / max(dot(mc, LW), 1e-3), .5, 1.8), mg);
	}
	float loc = clamp(length(m - m2) * 7. + length(m2 - soft) * 2.2, 0., 1.);
	float turb = smoothstep(.30, .75, textureGrad(uTurb, uv * vec2(5., 2.6) + sh * .05 + .37, g.dx * 5., g.dy * 5.).g * .6 + loc * .8);
	float act = .22 + .55 * loc + .65 * turb;
	// Close up the threads of the flow would look like marbled paper: less of them, and heaps of cloud between them
	float cb = 0., cr = 0.;
	if (nk > 0.) {
		vec2 kq = (q1 * 2.3 + q2) * .9 + (B.rg - .5) * .3, gk = vec2(uTN.y * 2.3 + uTN.z) * .9 * vec2(1., .5);
		vec2 g1 = max(abs(g.dx * gk), .007), g2 = max(abs(g.dy * gk), .007);
		vec4 K = textureGrad(uCld, kq, g1, g2), K2 = textureGrad(uCld, kq + ls * vec2(.02, -.02), g1, g2), Kf = textureGrad(uCld, kq * 3.7 + .3, g1 * 2., g2 * 2.);
		cb = ((K.r - .5) * .8 + (Kf.r - .5) * .45 * K.r) * nk;
		cr = (K.r - K2.r) * nk;
		w.z *= 1. - .72 * nk;
		w.y *= 1. - .35 * nk;
	}
	float n = (A.r - .5) * w.x + (B.r - .5) * w.y + (C.r - .5) * w.z + cb * uAmp.y * .9;
	n *= act * 1.7;
	// Relief: difference in brightness towards the sun (high clouds = bright)
	vec4 B2 = tq(g, 1, q1 + ls * vec2(.010, -.012)), C2 = tq(g, 2, q2 + ls * vec2(.012, -.012));
	float slope = length(lt);
	float rel = ((B.r - B2.r) * w.y * 1.5 + (C.r - C2.r) * w.z * 1.7 + cr * uAmp.y * 2.6) * uRelief * act * slope * (1. + 1.6 * sstep(.5, 0., m0));
	vec3 col = m * exp(n * 1.25);
	col *= mix(vec3(1.), n < 0. ? uLo : uHi, clamp(abs(n) * 2.4, 0., 1.) * .62);
	col = clamp(col, 0., 1.2) * uGain;
	float lu = dot(col, LW);
	col = max(lu + (col - lu) * uSat, 0.);
#ifdef UVPAT
	{   // faint pattern of what absorbs ultraviolet
		float p = textureGrad(uUvp, uv, g.dx, g.dy).r;
		col *= mix(vec3(1.), mix(vec3(.80, .70, .50), vec3(1.05, 1.05, 1.06), smoothstep(.15, .85, p)), uUvk);
	}
#endif
#ifdef CIRRUS
	{   // pale bands, a dark eddy, long clouds of methane (only from afar, close up the volume takes over)
		float la = asin(clamp(d.y, -1., 1.)), lo = uv.x * 6.2831853;
		float bn = textureLod(uTurb, vec2(.31, uv.y * 2.3), 3.).r + .6 * textureLod(uTurb, vec2(.77, uv.y * 6.1), 3.).g - .8;
		col *= 1. + bn * vec3(.34, .20, .09);
		vec2 e = vec2(mod(lo - 2.2 + 3.14159265, 6.2831853) - 3.14159265, la + .36) * vec2(cos(.36), 1.) / vec2(.21, .095);
		e.y += (A.r - .5) * .5;
		float r2 = dot(e, e), sp = exp(-r2 * r2 * .8);
		col *= mix(vec3(1.), vec3(.76, .85, .92), sp * .75);
		vec2 ka = vec2(1., 30.), kb = vec2(2., 84.), qa = uv * ka + vec2(A.r * .05 + sh.x * .4, A.g * .15), qb = uv * kb + vec2(B.r * .05 + .4, B.g * .16);
		float f = textureGrad(uTurb, qa, g.dx * ka * 2.5, g.dy * ka * 2.5).r * .68 + textureGrad(uTurb, qb, g.dx * kb * 2., g.dy * kb * 2.).g * .32;
		float zone = exp(-sq((la + .60) / .13)) + .75 * exp(-sq((la - .46) / .11)) + .45 * exp(-sq((la + 1.2) / .07)) + .10;
		float pt = smoothstep(.42, .66, textureLod(uTurb, vec2(uv.x * 2. + .2, uv.y * 3.), 2.).b);
		float ci = smoothstep(.46, .80, f + (zone - .75) * .16) * min(zone, 1.) * (.25 + .75 * pt) + exp(-sq(length((e - vec2(.1, -1.25)) * vec2(.9, 3.6)))) * smoothstep(.36, .62, f) * .9;
		col = mix(col, vec3(.80, .92, 1.), clamp(ci, 0., 1.) * .62 * uAir);
	}
#endif
	float mz = (m0 + .045) / 1.045;
	mz = mz > 0. ? mz * smoothstep(-.06, .10, m0) : 0.;
	float I = pow(max(mz, 1e-5), uMinK) * pow(mu, uMinK - 1.) * clamp(1. + rel * 2.6, .35, 1.8);
	float s = 1.;
	vec3 P = vec3(d.x, d.y * uFl, d.z) * uRad;
#ifdef RINGS
	{   // where the ray to the sun meets the plane of the rings; the width of the half shadow picks the level of the profile
		float t = -P.y / L.y, r = length(P.xz + L.xz * t), rw = fwidth(r);
		if (P.y * L.y < 0.) {
			float u = (r - uR01.x) / (uR01.y - uR01.x);
			if (u > 0. && u < 1.) {
				float pen = t * .00049 / (uR01.y - uR01.x) * 4096., fw = rw / (uR01.y - uR01.x) * 4096.;
				float tau = textureLod(uProf, vec2(u, .5), max(0., log2(max(pen, fw)))).a;
				s *= exp(-tau / max(abs(L.y), .004) * .9);
			}
		}
	}
#endif
	mat4 moons = mat4(uMoon0, uMoon1, uMoon2, uMoon3);
	for (int i = 0; i < 4; i++) {
		vec4 M = moons[i];
		if (M.w <= 0.) continue;
		vec3 o = M.xyz - P;
		float t = dot(o, L);
		if (t < 0.) continue;
		float q = length(o - L * t), pe = t * .00093 * .5;
		float um = smoothstep(M.w - pe, M.w + pe, q);
		s *= max(um, 1. - min(1., sq(M.w / max(pe, 1.))));
	}
	vec3 c = uE * col / GLOBE_PI * I * s;
#ifdef RINGS
	// Light of the rings on the night side
	vec3 cn = mix(vec3(lu), col, .58);
	c += uE * cn / GLOBE_PI * uNight * smoothstep(0., .35, abs(d.y)) * (1. - .6 * abs(d.y)) * sstep(.2, -.2, m0);
#else
	c += uE * col * uNight;
#endif
	if (uAir > 0.) {   // thin layer of air that scatters blue
		float mv = max(mu, .045), ms = max(m0 + .05, .02);
		vec3 To = exp(-uRayT / mv), tt = uRayT * (1. / mv + 1. / ms);
		vec3 La = uE * (3. / (16. * GLOBE_PI)) * (1. + sq(dot(V, L))) * ms / (ms + mv) * (1. - exp(-tt)) * smoothstep(-.08, .12, m0) * 1.5 * s;
		c = mix(c, c * To + La, uAir);
	}
	ALBEDO = c * rim;
}
