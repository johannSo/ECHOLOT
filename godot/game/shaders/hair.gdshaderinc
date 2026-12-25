// Threads turned towards the camera (HAIR_GLSL of src/entities/creatures/hair.ts): never thinner than about 1.8 pixels, they
// fade instead. For vertex(): crHair(MODELVIEW_MATRIX, abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y, …).
// p: middle, d: direction, both in the axes of the object. side -1…1, r: radius. Returns the place, writes cover 0…1.
vec3 crHair(mat4 toView, float pixels, vec3 p, vec3 d, float side, float r, out float cover, out vec3 nrm) {
	vec3 vp = (toView * vec4(p, 1.)).xyz, vd = normalize(mat3(toView) * d + 1e-6), toEye = normalize(-vp), sd = normalize(cross(vd, toEye) + 1e-6);
	float px = max(-vp.z, .01) * 2. / pixels;
	r *= length(toView[0].xyz);   // units of the body to metres
	float w = max(r, px * .9);
	cover = clamp(r / w, 0., 1.);
	mat3 inv = transpose(mat3(toView));
	nrm = normalize(inv * toEye);
	return p + inv * (sd * side * w) / dot(inv[0], inv[0]);
}
