shader_type spatial;
render_mode blend_premul_alpha, depth_draw_always, cull_front, fog_disabled, shadows_disabled, ambient_light_disabled;
// Only the depth of the nearest grazers, drawn before grazer_shell: then nothing but the nearest layer of gelatine is seen.
#include "grazer_shell.gdshaderinc"

void fragment() {
	ALBEDO = vec3(0.);
	ALPHA = 0.;
}

void light() {
}
