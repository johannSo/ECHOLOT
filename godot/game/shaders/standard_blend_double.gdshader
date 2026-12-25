shader_type spatial;
render_mode fog_disabled, specular_occlusion_disabled, depth_draw_never, cull_disabled;
// Transparent models, seen from both sides
#define STD_BLEND
#include "standard_body.gdshaderinc"
