shader_type spatial;
render_mode ambient_light_disabled, specular_disabled, fog_disabled, cull_back;
// A wall of broken ice with the dust of the ground on its ledges
#define MICRO
#define PATCH
#define CLIFF
#include "terrain.gdshaderinc"
