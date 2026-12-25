shader_type spatial;
render_mode ambient_light_disabled, specular_disabled, fog_disabled, skip_vertex_transform, cull_back;
// The ground, with small shadows of crumbs and pebbles close up.
#define MICRO
#include "terrain.gdshaderinc"
