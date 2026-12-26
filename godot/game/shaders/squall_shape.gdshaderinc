// The gust front on Titan along one ray: SQUALL_GLSL of src/render/squall.ts. Used by the stage of the storm
// (post/squall.glsl) and, through squall.gdshaderinc, by surfaces that mirror the wall, such as the methane sea. So this
// file keeps to what both languages know. Needs vn2, sstep, uUp and the uniforms uSqW, uSqX, uSqC, uSqA, uSqT and uSqS.

float sqFill(float q) { return q <= 0. ? 0. : q < 24. ? q * q / 48. : q - 12.; }

// How far a place (relative to the camera) lies behind the front along the wind; negative = in the storm
float sqSide(vec3 p) { return uSqA.x + dot(p, uSqW); }

// ro relative to the camera, tS = distance of what stands behind. Result: light (times cover), cover.
vec4 squall(vec3 ro, vec3 rd, float tS) {
	float w = dot(rd, uSqW), y = dot(rd, uUp), x = dot(rd, uSqX), s = sqSide(ro), h = max(.3, uSqA.y + dot(ro, uUp));
	float X = dot(ro, uSqX) + uSqT.y, L = uSqA.w, tt = uSqT.x, iw = 1. / (abs(w) < 1e-3 ? (w < 0. ? -1e-3 : 1e-3) : w), P = 1.;
	vec4 A = vec4(0.);
	{
		// Even haze of rain in the band, open above: exact length of the way, so there is no grain.
		s += 16. * (vn2(vec2((X + x * clamp(-s * iw, 0., 700.)) * .045, tt * .35)) - .5);
		float ta = -s * iw, tb = (-L - s) * iw, t0 = max(0., min(ta, tb)), t1 = min(tS, max(ta, tb));
		if (y > 0.) t1 = min(t1, 190. / max(y, 1e-4));
		if (y < 0.) t1 = min(t1, (h + 3.) / -y);
		float len = max(0., t1 - t0), far = exp(-t0 / 3400.);
		// Lobed edge; the density grows over 24 m
		float q0 = -s - w * t0, od = abs(w) > .02 ? abs(sqFill(q0 - w * len) - sqFill(q0)) / abs(w) : len * clamp(q0 / 24., 0., 1.);
		float side = sstep(5200., 900., abs(x) * t0), he = h + y * t0, top = 150. + 70. * vn2(vec2((X + x * t0) * .0052, 4.1)), hm = h + y * (t0 + .35 * len);
		// Frayed at the sides and above; thinner from outside, so that the showers keep their shape. Distance takes contrast, not cover.
		float a = (1. - exp(-od * (.0175 + .009 * exp(-max(hm, 0.) / 18.)))) * side * (t0 > 1. ? sstep(top, top - 75., he) : 1.);
		a *= 1. - .4 * sstep(0., 90., t0);
		vec3 c = uSqC * mix(1.02 + .5 * (w * uSqS.x + x * uSqS.y), mix(.13, .70, sstep(0., 170., hm)), far);
		A += vec4(c, 1.) * a;
		P *= 1. - a;
	}
	// Veils of rain: four upright planes one behind the other, the first with the whirling edge of spray
	for (int i = 0; i < 4; i++) {
		float sp = i == 0 ? -3. : i == 1 ? -34. : i == 2 ? -88. : -176., t = (sp - s) * iw;
		if (t <= 0. || t >= tS * 1.02) continue;
		float H = h + y * t, l = X + x * t, k = float(i) * 17.3;
		if (H < -4. || H > 1500.) continue;
		float near = sstep(5200., 900., abs(x) * t) * sstep(4., 60., t) * exp(-t / 3400.) * sstep(tS * 1.02, tS * .97, t);
		float n = vn2(vec2((l + H * .16) * .017 + k, H * .0021 + tt * .05)) * .65 + vn2(vec2((l + H * .16) * .071 - k, H * .006 + tt * .21)) * .35;
		float q = .66 * sstep(.30, .80, n) * sstep(230., 90., H);
		vec3 cc = uSqC * mix(.13, .34, sstep(0., 180., H));
		if (i == 0) {
			float hn = 7. + 17. * vn2(vec2(l * .019, tt * .33)) + 8. * vn2(vec2(l * .083 + tt * .4, tt * .6));
			float e = sstep(hn, hn * .25, H) * (.62 + .38 * vn2(vec2(l * .16 - tt * .7, H * .22 - tt * .9)));
			q = max(q, .9 * e);
			cc = mix(cc, uSqC * (.24 + .62 * sstep(0., hn, H)), e * .85);
		}
		if (i == 1) {
			float b = vn2(vec2(l * .0061 + 3., 1.7)) * 60., m = sstep(80. + b, 150. + b, H) * exp(-max(H - 150., 0.) / (110. + b));
			q = max(q, .72 * m);
			cc = mix(cc, uSqC * mix(.30, .75, sstep(120., 420., H)), m);
		}
		q *= near;
		A += vec4(cc, 1.) * q;
		P *= 1. - q;
	}
	// Collar: a low dark roll of cloud that runs ahead of the front; from below a ceiling with a frayed edge
	float tc = (74. - s) * iw;
	if (tc > 0. && tc < tS) {
		float H = h + y * tc, l = X + x * tc, b = 34. * vn2(vec2(l * .0062, 2.3)) + 12. * vn2(vec2(l * .033, tt * .06)), lum = vn2(vec2(l * .017 + tt * .02, H * .04 - tt * .07));
		float q = sstep(82. + b, 98. + b, H) * sstep(200. + b, 125. + b, H) * (.6 + .4 * lum) * sstep(10., 110., tc) * sstep(5200., 900., abs(x) * tc) * exp(-tc / 3400.) * .92;
		A += vec4(uSqC * (mix(.12, .60, sstep(88. + b, 190. + b, H)) + .20 * (lum - .5)), 1.) * q;
		P *= 1. - q;
	}
	if (y > .004) {
		float t = (118. - h) / y;
		if (t > 0. && t < tS) {
			float sd = s + w * t, l = X + x * t, e = 74. + 46. * (vn2(vec2(l * .0062, 2.3)) - .5) + 24. * (vn2(vec2(l * .03, sd * .03)) - .5);
			float n = sstep(.22, .80, vn2(vec2(l * .008 + 7. + sd * .004, sd * .024 - tt * .07)) * .62 + vn2(vec2(l * .029, sd * .066 - tt * .17)) * .38);
			float q = sstep(e, e - 52., sd) * sstep(-L - 190., -L + 10., sd) * (.52 + .42 * n) * exp(-t / 2600.);
			A += vec4(uSqC * mix(.07, .52, n), 1.) * q;
			P *= 1. - q;
		}
	}
	float o = (1. - P) * uSqA.z;
	return vec4(A.rgb / max(A.a, 1e-4) * o, o);
}
