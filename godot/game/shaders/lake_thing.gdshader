shader_type spatial;
render_mode fog_disabled, specular_occlusion_disabled, shadows_disabled;
// Things in the water without light effects of their own: the capsule, its lamps, the ping light of the probe
#include "lake.gdshaderinc"
#include "water_body.gdshaderinc"
