shader_type spatial;
render_mode ambient_light_disabled, specular_disabled, fog_disabled, cull_back;
// A cover of snow that ends in patches; what lies below shows between them
#define MICRO
#define PATCH
#define CLIFF
#define CLIFF_EDGE
#include "terrain.gdshaderinc"
