shader_type spatial;
render_mode unshaded, cull_front, fog_disabled, shadows_disabled;
// What stands in the light of the capsule's lamps, seen from a lamp: the distance along its axis (lake_shadow.gdshaderinc).
// Only the far sides are drawn, as three.js does it.
void fragment() {
	ALBEDO = vec3(-VERTEX.z / 45.);
}
