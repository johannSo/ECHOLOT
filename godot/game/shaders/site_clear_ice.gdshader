shader_type spatial;
render_mode ambient_light_disabled, specular_disabled, fog_disabled, cull_back;
// The clear ice of Triton (iceMat of src/entities/sites/triton_feld.ts): dark depth, long breaks as curtains in the ice, stacked
// bubbles of gas, Neptune as a roughly mirrored disk, frost, and the light of the choir from below. Not transparent: what lies
// below is calculated, so nothing of the picture has to be read.
#include "surf.gdshaderinc"
#include "noise.gdshaderinc"
#include "choir.gdshaderinc"

const int COLONIES = 11;

uniform sampler2D uNr : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D uSnA : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D uSnN : filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 uOff;            // middle of the choir in the axes of the place
uniform vec4 uBl[12];         // blocks on the ice: place, size, 1 = there is one
uniform vec4 uKol[COLONIES];  // colonies: place, radius, strength
uniform vec4 uNep = vec4(0., 1., 0., .07);   // direction to Neptune, its angular radius
uniform vec3 uNepCol;
uniform vec4 uHit = vec4(0., 0., 99., 0.);   // the knocker: place, seconds since its last blow
uniform vec3 uLake;           // middle and radius of the lake
uniform vec3 uHz;             // haze
uniform float uSoft = 1.;

varying vec3 vRel;
varying vec3 vO;
varying vec3 vSun;   // from fragment() to light()

void vertex() {
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
	vO = VERTEX - uOff;
	NORMAL = vec3(0., 1., 0.);
}

// How dense the choir is: near by the colonies that were set, far off islands of the same kind with much dark ice between them
float dens(vec2 a) {
	float s = 0.;
	for (int i = 0; i < COLONIES; i++) {
		vec2 q = (a - uKol[i].xy) / uKol[i].z;
		s += uKol[i].w * exp(-dot(q, q) * .9);
	}
	float f = smoothstep(.50, .66, crFbm(a * .0092 + 2.) + .22 * (crFbm(a * .05) - .5));
	return max(min(s, 1.), f * smoothstep(uRad.x * .62, uRad.x, length(a)));
}

// Bent in corners, not in curves
float zick(float x, float s) {
	float i = floor(x);
	return mix(crH2(vec2(i, s)), crH2(vec2(i + 1., s)), x - i) - .5;
}

// A family of almost upright breaks, distance L, direction d. x = line on the surface, y = curtain below it (where the
// refracted ray of sight meets the break)
vec2 breaks(vec2 p, vec2 par, vec2 d, float L, float sd, float dep, float fw) {
	vec2 g = vec2(-d.y, d.x);
	float al = dot(p, g), t = dot(p, d) / L + .05 * sin(al * .9 / L + sd) + (1.7 * zick(al * .16, sd) + .55 * zick(al * .63, sd + 2.) + .10 * zick(al * 3.1, sd + 4.)) / L;
	float i = floor(t), h = crH2(vec2(i, sd)), sg = (t - i - .25 - .5 * h) * L, on = smoothstep(.34, .44, crN2(vec2(al / (L * 1.3) + h * 37., i + sd)));
	float w = .003 + .012 * h * h * crH2(vec2(floor(al * .63), i)), line = on * sstep(w + fw, w * .3, abs(sg)) * min(1., w * 2.2 / fw), k = dot(par, d) + (h - .5) * 1.1;
	k = abs(k) < .03 ? (k < 0. ? -.03 : .03) : k;
	float z = -sg / k, cur = 0.;
	if (z > 0. && z < dep) {
		float a2 = al + dot(par, g) * z, dp = dep * (.20 + .80 * crN2(vec2(a2 * .45, i * 3. + sd)));
		float f = .25 + 1.5 * crN2(vec2(a2 * 1.3 + z * 2.2, z * 1.6 + h * 20.)) * crN2(vec2(a2 * .5 - z * .6, 9. + h * 7.));
		f += .6 * smoothstep(.75, 1., sin((z + .35 * crN2(vec2(a2 * .8, h * 9.))) * 13.));   // lines where the break came to rest, splinters
		f *= .35 + 1.5 * crN2(vec2(a2 * 5.3 + z * 2., z * 2.6 + h * 31.)) * (.5 + crN2(vec2(a2 * 17., z * 5. + h * 13.)));
		cur = on * sstep(dp, dp * .1, z) * exp(-z * .65) * f;
	}
	return vec2(line, cur);
}

// Bubbles of gas: flat disks, caught one above the other as the ice froze
float bubbles(vec2 p, vec2 par, float dist, float fw) {
	float m = smoothstep(.55, .70, crFbm(p * .085 + 20.)) * (1. - smoothstep(5., 17., dist)), s = 0.;
	if (m <= 0.) return 0.;
	for (int k = 0; k < 5; k++) {
		float fk = float(k), z = .08 + .24 * fk * (1. + .12 * fk);
		vec2 q = p + par * z;
		q += .9 * vec2(crN2(q * .75), crN2(q * .75 + 9.)) + .16 * vec2(crN2(q * 3.1 + 3.), crN2(q * 3.1 + 17.));
		q = mat2(vec2(.83, .56), vec2(-.56, .83)) * q / .34;
		vec2 c = floor(q);
		float id = crH2(c);
		if (id < .58 || crH2(c + fk * 3.7 + 1.) < .3) continue;
		vec2 o = .5 + .30 * vec2(crH2(c + 4.) - .5, crH2(c + 8.) - .5), v = q - c - o;
		float R = (.07 + .17 * id * id) * (.55 + .8 * crH2(c + fk * 7.)), d = length(v) * (1. + .12 * sin(atan(v.y, v.x) * 3. + id * 40.)), e = .03 + fw * 3.;
		s = max(s, (.34 * sstep(R + e, R - .12, d) + .34 * sstep(e + .018, 0., abs(d - R + .02))) * exp(-z * .75));
	}
	return s * m;
}

void fragment() {
	mat3 toPlace = transpose(mat3(MODEL_MATRIX));
	vec3 V = normalize(-vRel), up = normalize(vRel - uPlanet.xyz), Vl = toPlace * V, Sl = toPlace * uSunDir;   // l: axes of the place, y = up
	float dist = length(vRel), cosV = max(Vl.y, .0015);
	vec2 xz = vO.xz;
	vec3 Rf = refract(-Vl, vec3(0., 1., 0.), 1. / 1.31);
	vec2 par = Rf.xz / max(.2, -Rf.y);
	float lx = length(dFdx(xz)), ly = length(dFdy(xz)), fw = max(lx, ly), fq = sqrt(lx * ly) + 1e-4;
	// Surface: almost polished, long flat waves
	vec3 n1 = texture(uNr, xz / 6.).xyz * 2. - 1., n2 = texture(uNr, xz.yx / 31. + .3).xyz * 2. - 1.;
	float nf = exp(-dist * .02);
	vec2 nn = n1.xy * .075 * nf + n2.xy * (.035 + .04 * nf) * exp(-dist * .0012);
	// Edge of snow at the shore, a few drifts of frost
	float shore = length(xz - uLake.xy) - uLake.z, sn = crFbm(xz * .11 + 7.) - .5, fr = crFrost(xz), rim = smoothstep(-11., 1., shore + sn * 26.), grain = crFbm(xz * 2.3);
	fr = max(fr, smoothstep(.35, .62, rim + (grain - .5) * .6));
	float breath = smoothstep(.46, .70, crFbm(xz * vec2(.05, .12) + 20.)) * (.35 + .65 * crFbm(xz * vec2(1.1, 3.) + 3.)) * .04;
	for (int i = 0; i < 12; i++) {
		if (uBl[i].w <= 0.) continue;
		vec2 q = xz - uBl[i].xy;   // snow at the foot of the blocks, longer in the lee
		q.x *= q.x > 0. ? .5 : 1.;
		fr = max(fr, sstep(1.5, .7, length(q) / uBl[i].z + (grain - .5) * .9));
	}
	vec3 sA = texture(uSnA, xz / 4.3).rgb, sN = texture(uSnN, xz / 4.3).xyz * 2. - 1.;
	fr = clamp(fr, 0., 1.);
	// Breaks in three sizes, bubbles
	vec2 da = normalize(vec2(.82, .57)), db = normalize(vec2(-.35, .94)), dc = normalize(vec2(.98, -.20));
	vec2 ba = breaks(xz, par, da, 29., 1., 1.3, fq) * exp(-dist * .012), bb = breaks(xz, par, db, 64., 5., 2.4, fq) * exp(-dist * .004), bc = breaks(xz, par, dc, 150., 9., 3.6, fq);
	float la = .25 + .95 * abs(dot(da, Sl.xz)), lb = .25 + .95 * abs(dot(db, Sl.xz)), lc = .25 + .95 * abs(dot(dc, Sl.xz));
	float line = ba.x * .6 + bb.x + bc.x, cur = ba.y * .55 + bb.y * .8 + bc.y, caught = ba.y * .55 * la + bb.y * .8 * lb + bc.y * lc + line * .75, bub = bubbles(xz, par, dist, fq);
	float veil = smoothstep(.40, .78, crFbm((xz + par * 1.6) * .06 + 1.7));
	vec3 alb = mix(vec3(.0010, .0026, .0040), vec3(.0032, .0085, .0125), veil) + vec3(.60, .62, .62) * breath;
	alb = mix(alb, min(sA * vec3(1.62, 1.40, 1.28), .86) * (.82 + .34 * grain), fr);
	vec2 fn = sN.xy * .9 * nf;
	vec3 Nl = normalize(mix(normalize(vec3(nn.x, 1., nn.y)), vec3(fn.x, 1., fn.y), fr)), N = normalize(mat3(MODEL_MATRIX) * Nl);
	float edge = fr * (1. - fr) * 4., high = smoothstep(-.02, .012, dot(up, uSunDir));
	// "lit" is the share of the sun without the shadow maps; "sun" is multiplied by them in light().
	float lit = dot(up, uSunDir) > -.05 ? 1. : 0.;
	if (lit > 0.) lit *= farShadow(vRel + up * 2., up, 0.);
	lit *= high;
	vec4 M = vec4(0., mix(.14, .85, fr), 0., mix(.75, .5, fr));
	vec3 sun = surfBRDF(alb, N, V, uSunDir, M) * uSunColor * lit, col = alb / ECHO_PI * (uAmbSky * skyVis(N, up) + uAmbGround * .08);
	float clr = 1. - fr;
	// Breaks and bubbles stand in the ice: low sunlight hits them fully, deeper it turns blue. In clear ice light scatters
	// from all sides into the shadow, so only a part of it follows the shadow maps.
	vec3 seen = clr / ECHO_PI * (vec3(.50, .68, .78) * caught * 1.05 + vec3(.55, .66, .70) * bub * .30 + vec3(.0020, .0062, .0095) * (.35 + veil));
	col += seen * (uSunColor * .72 * .8 * high + uAmbSky * .7);
	sun += seen * uSunColor * .28 * lit * .8 * high;

	// ---- Reflection ----
	float F = .018 + .982 * pow(1. - clamp(dot(N, V), 0., 1.), 5.);
	F *= 1. - .95 * fr;
	F = min(F, .88) * (1. - 6. * breath);
	vec3 Rl = reflect(-Vl, Nl);
	Rl.y = abs(Rl.y);
	Rl = normalize(Rl);
	{   // Neptune: roughness blurs the mirrored ray far in height and hardly across (low view): a long, soft disk
		vec3 Q = toPlace * uNep.xyz;
		float eN = asin(clamp(Q.y, -1., 1.)), el = asin(clamp(Rl.y, 0., 1.)), dz = atan(Rl.x * Q.z - Rl.z * Q.x, dot(Rl.xz, Q.xz)) * cos(eN), r = uNep.w;
		float jt = h12(FRAGCOORD.xy) - .5, se = .050 + .02 * crN2(xz * .7), sa = se * max(sin(max(el, eN)), .10) + .016, cv = 0., ws = 0.;
		// Waves and dull places tear the picture into stripes, towards the viewer it fades
		float ld = log(max(dist, .5)), azq = dz / r;
		float str = crN2(vec2(ld * 26. + azq * .5, azq * 1.3 + 4.)) * .6 + crN2(vec2(ld * 71., azq * 2.6 + 9.)) * .4, mt = crFbm(xz * vec2(.35, .22) + 31.);
		dz += r * (1.1 * (crN2(vec2(ld * 11., 2.)) - .5) + .8 * (crN2(vec2(ld * 37., 7.)) - .5));
		float fades = sstep(eN + r * 1.25, eN - r * .7, el);
		for (int i = -4; i <= 4; i++) {
			float x = (float(i) + jt) * .6, w = exp(-x * x * .5), y = (el + x * se - eN) / r, hw = y * y < 1. ? sqrt(1. - y * y) * r : 0.;
			cv += w * smoothstep(-sa, sa, hw - abs(dz)) * sstep(1.12, .88, abs(y));
			ws += w;
		}
		cv /= ws;
		col += F * uNepCol * cv * mix(1., smoothstep(.22, .72, str) * 1.35, .8) * (.35 + 1.1 * sstep(.62, .38, mt)) * mix(.25, 1., fades);
		// Haze above the horizon is mirrored as a narrow seam
		col += F * uHz * exp(-el * 13.) * (.55 + .45 * dot(normalize(Rl.xz), normalize(Sl.xz)));
	}
	{
		vec3 H = normalize(uSunDir + V);
		float nh = max(dot(N, H), 0.), a2 = pow(.14, 4.), k = nh * nh * (a2 - 1.) + 1., D = a2 / (3.14159 * k * k), Fh = .018 + .982 * pow(1. - max(dot(H, V), 0.), 5.);
		sun += uSunColor * lit * min(D * .25 / max(cosV, .05) * Fh, 30.) * max(dot(up, uSunDir), 0.) * (1. - .95 * fr);
	}
	for (int i = 0; i < 2; i++) {
		vec3 L, light = lampIrradiance(i, vRel, L);
		if (light.r + light.g + light.b > 0.) {
			vec4 Ml = vec4(M.x, mix(.22, .85, fr), .9 * clr, M.w);
			col += surfBRDF(alb + clr * (vec3(.006, .013, .017) + .30 * vec3(.6, .72, .78) * (cur + line * .6 + bub * .7)), N, V, L, Ml) * light;
		}
	}

	// ---- Light of the choir ----
	vec2 pa = xz + par * 1.7;
	float d = length(xz), dn = dens(pa), glow = (.012 + crWave(pa, 0.)) * uGlow * uInt, path;
	vec3 tone = crTone(.40 + .35 * dn);
	{   // front: a bright crest, behind it the whole ice goes on glowing
		float q = length(xz - uP.xz) - uFront.x + uFront.y * 1.2 * (crFbm(xz * .021) - .5), x = q / (uFront.y * .38);
		glow += uFront.z * exp(-x * x) * uGlow * uInt * 1.2;
		path = uFront.z * uInt * uGlow * (exp(-x * x) + (q < 0. ? .22 * exp(q / (uFront.y * 2.6)) : 0.));
	}
	// Spread softly in the ice; breaks and bubbles catch it, frost above it glows like milk
	vec3 em = tone * glow * ((.007 + .12 * dn * dn) * (.6 + .6 * veil) * clr + (cur * .32 + line * .30 + bub * .30) * (.10 + .90 * dn) * clr + (.035 + .08 * edge) * (.15 + dn) * fr * (.6 + .6 * grain));
	em += mix(vec3(.30, .74, .80), vec3(.95, .86, .66), smoothstep(.35, 1.5, path / max(uFront.z * uInt * uGlow, 1e-9))) * path * (.055 + .05 * veil + .22 * dn + .35 * (line + cur)) * (1. - .6 * fr);
	// Beyond the single rosettes: cells of the same size, seen at a low angle as a shimmer
	float ff = smoothstep(uRad.x * .66, uRad.x * .98, d);
	if (ff > 0. && dn > .004) {
		vec2 q = pa / 2.7 + .7 * vec2(crN2(pa * .23), crN2(pa * .23 + 7.));
		float cn = crH2(floor(q)), sm = clamp(fw / 2.7 * 1.6, 0., 1.);
		vec2 jo = .5 + .3 * vec2(crH2(floor(q) + 5.) - .5, crH2(floor(q) + 9.) - .5), e = fract(q) - jo;
		float ray = .5 + .5 * sin(atan(e.y, e.x) * 7. + cn * 40.);
		float cel = mix(exp(-dot(e, e) * (9. + 10. * ray)) * smoothstep(.30, 1., cn) * 3.2, .52, smoothstep(.10, .55, sm));
		em += crTone(.45 + .4 * cn) * .34 * uInt * uGlow * cel * dn * dn * (.016 + crWave(pa, .05)) * ff * (1. - .82 * fr);
	}
	{   // blow of the knocker: a ring that runs out
		float x = length(xz - uHit.xy) - uHit.z * 24.;
		em += vec3(.42, .78, .82) * uInt * uHit.w * .5 * exp(-x * x * .35) * exp(-uHit.z * 1.5) * (.05 + cur + line * .6 + bub + fr * .25);
	}
	col += em * uSoft * (1. - .7 * F);
	// Haze in the distance
	col += uHz * (1. - exp(-dist / 9000.));
	vSun = sun;
	ALBEDO = vec3(0.);
	SPECULAR = 0.;
	ROUGHNESS = 1.;
	EMISSION = col;
}

void light() {
	if (LIGHT_IS_DIRECTIONAL) SPECULAR_LIGHT += vSun * ATTENUATION;
}
