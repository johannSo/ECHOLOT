shader_type spatial;
render_mode unshaded, fog_disabled, shadows_disabled, skip_vertex_transform, cull_disabled;
// Casters of the scattered rocks.
#include "globals.gdshaderinc"
#include "rock_point.gdshaderinc"

void vertex() {
	vec4 p, n;
	vec3 up;
	VERTEX = (VIEW_MATRIX * vec4(rockPoint(VERTEX_ID, rockRow(INSTANCE_ID, 0), rockRow(INSTANCE_ID, 1), rockRow(INSTANCE_ID, 2), p, n, up) + uScene, 1.)).xyz;
}
