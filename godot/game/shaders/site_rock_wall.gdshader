shader_type spatial;
render_mode ambient_light_disabled, specular_disabled, fog_disabled, cull_disabled;
// Walls and ceiling of a cave
#define VCOL
#define VOLUME
#define STRATA
#define SEEP
#define DOUBLE
#include "site_rock.gdshaderinc"
