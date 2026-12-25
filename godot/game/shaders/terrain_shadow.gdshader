shader_type spatial;
render_mode unshaded, fog_disabled, shadows_disabled, skip_vertex_transform, cull_disabled;
// Casters of the ground (DEPTH_VERT of src/render/terrain.ts). Two texels per tile.
#include "globals.gdshaderinc"
#include "tile.gdshaderinc"

void vertex() {
	vec3 rel;
	vec2 grid;
	tilePoint(ivec2(VERTEX.xy + .5), tileRow(INSTANCE_ID, 0), tileRow(INSTANCE_ID, 1).x, 1, rel, grid);
	VERTEX = (VIEW_MATRIX * vec4(rel + uScene, 1.)).xyz;
}
