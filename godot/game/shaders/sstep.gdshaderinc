// Like smoothstep, but also defined for falling edges (a > b), which the browser version uses a lot.
float sstep(float a, float b, float x) {
	float t = clamp((x - a) / (b - a), 0., 1.);
	return t * t * (3. - 2. * t);
}
