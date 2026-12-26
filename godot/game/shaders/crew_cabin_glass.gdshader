shader_type spatial;
render_mode fog_disabled, ambient_light_disabled, depth_draw_never;
// Clear pane of a helmet in the cabin
#define CREW_PART 0
#define STD_BLEND
#include "crew_cabin.gdshaderinc"
