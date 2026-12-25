shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_always, fog_disabled, shadows_disabled;
// Only the depth of the preview of a post; the colour follows in post_ghost.gdshader.
void fragment() {
	ALBEDO = vec3(0.);
	ALPHA = 0.;
}
