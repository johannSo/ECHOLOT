shader_type spatial;
render_mode ambient_light_disabled, specular_disabled, fog_disabled, cull_back;
// A piece of ground that belongs to a place (SitePlan.Patch)
#define MICRO
#define PATCH
#include "terrain.gdshaderinc"
