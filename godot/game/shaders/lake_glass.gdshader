shader_type spatial;
render_mode fog_disabled, specular_occlusion_disabled, shadows_disabled, depth_draw_never;
// The acrylic sphere of the capsule from outside
#define STD_BLEND
#include "lake.gdshaderinc"
#include "water_body.gdshaderinc"
