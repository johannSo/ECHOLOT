shader_type spatial;
render_mode unshaded, cull_disabled, fog_disabled, shadows_disabled;
// Snow on the floor of the crevice of Damascus Sulcus and the cushions of frost around the fans
#define FROST
#define GROUND_GAIN 1.3
#include "site_crevice.gdshaderinc"
