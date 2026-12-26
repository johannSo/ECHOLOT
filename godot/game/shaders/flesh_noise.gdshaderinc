// NOISE_GLSL of src/entities/creatures/flesh.ts, for living tissue and the ice above the choir of Triton.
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
