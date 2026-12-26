shader_type spatial;
render_mode ambient_light_disabled, specular_disabled, fog_disabled, cull_disabled;
// Scree at the foot of the walls
#define VCOL
#define VOLUME
#define STRATA
#define DOUBLE
#include "site_rock.gdshaderinc"
