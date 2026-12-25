shader_type spatial;
render_mode unshaded, fog_disabled, shadows_disabled;
// The green lamp of a post that beats with the heart (dress in src/game/posts.ts).
uniform float uK = 0.;
uniform float uBright = 1.;   // luminance that looks equally bright at every exposure

void fragment() {
	float c = abs(dot(normalize(NORMAL), normalize(VIEW)));
	ALBEDO = vec3(.42, 1., .55) * uBright * (.04 + uK * (.35 + c));
}
