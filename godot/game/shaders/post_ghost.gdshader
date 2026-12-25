shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, fog_disabled, shadows_disabled;
// Preview of a post: glass made of light, red where it cannot stand (shape in src/game/posts.ts). post_ghost_depth.gdshader
// has laid down its depth before, so nothing inside shines through.
uniform float uOk = 0.;
uniform float uT = 0.;
uniform float uBright = 1.;   // luminance that looks equally bright at every exposure

void fragment() {
	float f = 1. - abs(dot(normalize(NORMAL), normalize(VIEW)));
	f *= f;
	ALBEDO = mix(vec3(1., .21, .035), vec3(.92, .97, 1.), uOk) * uBright * (.52 + 1.05 * f);
	ALPHA = (.42 + .48 * f) * (.93 + .07 * sin(uT * 2.6));
}
