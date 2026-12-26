shader_type spatial;
render_mode ambient_light_disabled, specular_disabled, fog_disabled, cull_back;
// The same at the lowest quality level
#define PATCH
#define CLIFF
#define CLIFF_EDGE
#include "terrain.gdshaderinc"
