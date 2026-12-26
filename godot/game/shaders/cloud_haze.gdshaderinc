// What stands in the clouds is drawn after them (OVER in src/render/clouds.ts). This is the haze in front of it, up to the
// distance uCloudHaze.y. Render/AirVeil.cs keeps the pictures up to date; without clouds they change nothing.
uniform sampler2D uCloudL : hint_default_black, filter_linear, repeat_disable;    // light of the clouds, a = share they let through
uniform sampler2D uCloudD : hint_default_white, filter_nearest, repeat_disable;   // how far away they are in m
uniform vec2 uCloudHaze = vec2(0., 40.);                                          // haze in 1/m, greatest distance

// rgb = light the clouds add, a = share of the thing that is left. cover: how much of the background it hides.
vec4 cloudHaze(vec2 screen, float metres, float cover) {
	vec4 c = textureLod(uCloudL, screen, 0.);
	float d = textureLod(uCloudD, screen, 0.).r, op = 1. - c.a, z = min(metres, uCloudHaze.y);
	float a = max(smoothstep(d * .55, d * 1.5, z) * op, (1. - exp(-uCloudHaze.x * z)) * min(1., op * 1.3));
	return vec4(c.rgb / max(op, .04) * cover * a, 1. - a);
}
