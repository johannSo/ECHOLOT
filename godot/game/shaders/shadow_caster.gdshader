shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, fog_disabled;
// For meshes that only cast shadows, and only into cascades of a certain size: half the edge of the cascade in m, from and to.
uniform vec2 uCast = vec2(0., 1e9);

void vertex() {
	if (IN_SHADOW_PASS) {
		float extent = 1. / abs(PROJECTION_MATRIX[0][0]);
		if (extent < uCast.x || extent > uCast.y) VERTEX = vec3(0.);
	}
}

void fragment() {
	ALBEDO = vec3(0.);
}
