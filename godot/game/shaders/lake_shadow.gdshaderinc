// Shadows of the two lamps of the capsule. Entities/Lake/LampShadows.cs draws the distance along the axis of the lamp, as a
// share of LS_FAR, into a picture per lamp. Read like three.js (r188) does with PCFShadowMap: five samples on a turned disc,
// each of them the mean of four comparisons. Without a picture everything is lit. Needs globals.
uniform sampler2D uLampShadow0 : filter_nearest, repeat_disable, hint_default_white;
uniform sampler2D uLampShadow1 : filter_nearest, repeat_disable, hint_default_white;

const float LS_NEAR = .35, LS_FAR = 45., LS_SIZE = 1024., LS_RADIUS = 2.4, LS_BIAS = .0004, LS_NORMAL_BIAS = .035;

// p = place relative to the lamp, axis = its direction, edge = cosine of the outer cone
float lsRead(sampler2D map, vec3 p, vec3 axis, float edge, vec2 pixel) {
	float z = dot(p, axis);
	if (z <= 0. || z > LS_FAR) return 1.;
	vec3 right = normalize(cross(axis, vec3(0., 1., 0.))), up = cross(right, axis);
	vec2 at = vec2(dot(p, right), -dot(p, up)) / (z * sqrt(1. / (edge * edge) - 1.)) * .5 + .5;
	if (any(greaterThan(abs(at - .5), vec2(.5)))) return 1.;
	// The bias belongs to the depth of a projection; back to a distance
	float depth = LS_FAR / (LS_FAR - LS_NEAR) * (1. - LS_NEAR / z) - LS_BIAS, d = LS_NEAR / (1. - depth * (LS_FAR - LS_NEAR) / LS_FAR) / LS_FAR;
	float phi = fract(52.9829189 * fract(dot(pixel, vec2(.06711056, .00583715)))) * 6.28318531, lit = 0.;
	for (int i = 0; i < 5; i++) {
		float a = float(i) * 2.399963229728653 + phi;
		vec2 q = at + vec2(cos(a), sin(a)) * (sqrt((float(i) + .5) / 5.) * LS_RADIUS / LS_SIZE), f = fract(q * LS_SIZE - .5);
		vec4 k = step(vec4(d), textureGather(map, (floor(q * LS_SIZE - .5) + 1.) / LS_SIZE));   // lower left, lower right, upper right, upper left
		lit += mix(mix(k.w, k.z, f.x), mix(k.x, k.y, f.x), f.y);
	}
	return lit * .2;
}

// Share of the light of lamp i that arrives at p; n = normal of the mesh, both in scene axes
float lakeShadow(int i, vec3 p, vec3 n, vec2 pixel) {
	vec3 q = p + n * LS_NORMAL_BIAS;
	return i == 0 ? lsRead(uLampShadow0, q - uLampPos0, uLampDir0, uLampCos0.y, pixel) : lsRead(uLampShadow1, q - uLampPos1, uLampDir1, uLampCos1.y, pixel);
}
