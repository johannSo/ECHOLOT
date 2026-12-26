shader_type spatial;
render_mode unshaded, cull_disabled, fog_disabled, shadows_disabled;
// lake_cast for leaves with two sides
void fragment() {
	ALBEDO = vec3(-VERTEX.z / 45.);
}
