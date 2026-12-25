shader_type spatial;
render_mode unshaded, fog_disabled, shadows_disabled, cull_disabled, blend_premul_alpha, depth_draw_always;
// Dense parts of rings.
#define SOLID
#include "rings.gdshaderinc"
