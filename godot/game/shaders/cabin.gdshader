shader_type spatial;
render_mode fog_disabled, specular_occlusion_disabled, shadows_disabled;
// Inside the capsule: the lights of the lake without water in between
#define W_DRY
#include "lake.gdshaderinc"
#include "water_body.gdshaderinc"
