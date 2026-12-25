// For marks in the ground (tracks of wheels and boots). They do not draw a surface but multiply the ground by the ratio of
// its light with and without the relief: colour and shadows of the ground stay exactly as they are.
// The ratio depends on the shadow, which only light() knows. So fragment() leaves its parts here:
// lit = light on the relief, flat = on level ground; each without the sun, and what the sun adds.
varying vec3 vLit;
varying vec3 vLitSun;
varying vec3 vFlat;
varying vec3 vFlatSun;
varying vec3 vMark;    // factor on the ratio, its upper limit, coverage
varying vec3 vHalo;    // factor on everything

vec3 markRatio(float sun) {
	vec3 r = clamp((vLit + vLitSun * sun + 1e-7) / (vFlat + vFlatSun * sun + 1e-7) * vMark.x, 0., vMark.y);
	return mix(vec3(1.), r, vMark.z) * vHalo;
}

// Diffuse reflection of the ground: moon dust (Lommel-Seeliger), scattering in ice
float markShade(vec3 N, vec3 L, vec3 V, float lunar, float sss) {
	float nl = max(dot(N, L), 0.), nv = max(dot(N, V), .05);
	return mix(mix(nl, 2. * nl / (nl + nv) * .72, lunar), max(0., (dot(N, L) + .35) / 1.35) * .86, sss);
}

// Pulls a point towards the camera, so that it lies in front of the ground (depth is near / z).
vec4 markPosition(vec4 clip, float d, float base, float slope) {
	clip.z *= d / (d - min(d * .5, base + slope * d));
	return clip;
}
