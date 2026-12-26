shader_type spatial;
render_mode ambient_light_disabled, specular_disabled, fog_disabled, cull_back;
// Blocks in front of and inside of a cave
#define ORM
#define VOLUME
#include "site_rock.gdshaderinc"
