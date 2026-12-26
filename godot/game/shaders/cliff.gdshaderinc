// CLIFF_GLSL of src/entities/sites/icekit.ts: small shapes of broken ice, finer than the mesh of a wall.
// Needs noise.gdshaderinc and surf.gdshaderinc.

// Noise with its derivative: xyz = gradient, w = value 0…1.
vec4 nd3(vec3 x) {
	vec3 i = floor(x), w = x - i, u = w * w * w * (w * (w * 6. - 15.) + 10.), du = 30. * w * w * (w * (w - 2.) + 1.);
	float a = h13(i), b = h13(i + vec3(1., 0., 0.)), c = h13(i + vec3(0., 1., 0.)), d = h13(i + vec3(1., 1., 0.));
	float e = h13(i + vec3(0., 0., 1.)), f = h13(i + vec3(1., 0., 1.)), g = h13(i + vec3(0., 1., 1.)), h = h13(i + vec3(1., 1., 1.));
	float k1 = b - a, k2 = c - a, k3 = e - a, k4 = a - b - c + d, k5 = a - c - e + g, k6 = a - b - e + f, k7 = -a + b + c - d + e - f - g + h;
	return vec4(
		du * vec3(k1 + k4 * u.y + k6 * u.z + k7 * u.y * u.z, k2 + k5 * u.z + k4 * u.x + k7 * u.z * u.x, k3 + k6 * u.x + k5 * u.y + k7 * u.x * u.y),
		a + k1 * u.x + k2 * u.y + k3 * u.z + k4 * u.x * u.y + k5 * u.y * u.z + k6 * u.z * u.x + k7 * u.x * u.y * u.z);
}

// Small blocks between cracks: tilt per cell, z = distance to the crack, w = random.
vec4 kz(vec2 p) {
	vec2 n = floor(p), f = p - n, id = vec2(0.);
	float d1 = 9., d2 = 9.;
	for (int j = -1; j <= 1; j++) {
		for (int i = -1; i <= 1; i++) {
			vec2 g = vec2(float(i), float(j)), r = g + .1 + .8 * vec2(h12(n + g), h12(n + g + 41.7)) - f;
			float d = dot(r, r);
			if (d < d1) {
				d2 = d1;
				d1 = d;
				id = n + g;
			} else if (d < d2) {
				d2 = d;
			}
		}
	}
	return vec4(h12(id + 3.3) - .5, h12(id + 9.1) - .5, sqrt(d2) - sqrt(d1), h12(id + 17.7));
}

// Gradient of the fine relief in axes of the place, w = brightness; cr = depth of the cracks 0…1. px = size of a pixel in m.
vec4 kluft(vec3 p, vec3 n, float px, out float cr) {
	vec3 g = vec3(0.);
	float v = 0., L = 2.6, A = .95;
	cr = 0.;
	for (int o = 0; o < 5; o++) {
		float vis = sstep(L * .32, L * .09, px);
		if (vis <= 0.) break;
		vec4 q = nd3(p / L * vec3(1., 1.25, 1.) + float(o) * 17.3);
		// Folded noise: sharp ridges, flat hollows.
		float s = q.w * 2. - 1., r = sqrt(s * s + .012), k = o < 3 ? -s / r : 1.;
		g += q.xyz * k * A * vis * (o < 3 ? .60 : .42);
		v += (o < 3 ? .42 - r : q.w - .5) * vis * .4;
		L *= .47;
		A *= .86;
	}
	// Fixed directions of projection in steps of 45°: if they followed the normal, the pattern would tear far from the origin.
	float az = floor(atan(n.z, n.x + 1e-5) / .785398 + .5) * .785398;
	vec3 T = vec3(-sin(az), 0., cos(az)), B = vec3(0., 1., 0.);
	vec2 u = abs(n.y) > .8 ? p.xz : vec2(dot(p, T) + az * 7., p.y);
	u += .32 * (vec2(vn3(p * 1.1), vn3(p * 1.1 + 19.)) - .5) + .10 * (vec2(vn3(p * 4.), vn3(p * 4. + 19.)) - .5);
	for (int o = 0; o < 2; o++) {
		float S = o == 0 ? 1.3 : .42, vis = sstep(S * .24, S * .06, px);
		if (vis <= 0.) break;
		vec4 c = kz(u / S * vec2(1., .62) + float(o) * 31.);
		float on = smoothstep(.36, .66, vn3(p * (o == 0 ? .45 : 1.3) + 7. + float(o) * 5.));
		g += (T * c.x + B * c.y) * vis * on * (o == 0 ? 1. : .75);
		v += (c.w - .5) * .35 * vis * on;
		cr = max(cr, (1. - smoothstep(.0, .10 + px / S, c.z)) * min(1., .12 * S / px) * on * vis * smoothstep(.55, .75, vn3(p * vec3(1.3, .5, 1.3) + 60.)) * .7);
	}
	return vec4(g, clamp(v, -1., 1.));
}
