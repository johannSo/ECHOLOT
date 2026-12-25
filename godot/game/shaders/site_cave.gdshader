shader_type spatial;
render_mode ambient_light_disabled, specular_disabled, fog_disabled, cull_back;
// A piece of ground inside of a cave (SitePlan.Patch with an OccVolume)
#define MICRO
#define PATCH
#define VOLUME
#include "terrain.gdshaderinc"
