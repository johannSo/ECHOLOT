shader_type spatial;
render_mode unshaded, cull_front, fog_disabled, shadows_disabled;
// lake_cast for the tiles of the ceiling, which are bent as in lake_ice
#include "lake.gdshaderinc"
#include "ice_tile.gdshaderinc"

void vertex() {
	bendTile(VERTEX, NORMAL);
}

void fragment() {
	ALBEDO = vec3(-VERTEX.z / 45.);
}
