shader_type spatial;
render_mode fog_disabled, specular_occlusion_disabled, depth_draw_never;
// Clear pane of the helmet of somebody of the crew
#define CREW_PART 0
#define STD_BLEND
#include "crew_body.gdshaderinc"
