shader_type spatial;
render_mode fog_disabled, specular_occlusion_disabled, shadows_disabled, depth_draw_never;
// Window of the capsule and the mist on it, from inside
#define W_DRY
#define STD_BLEND
#include "lake.gdshaderinc"
#include "water_body.gdshaderinc"
