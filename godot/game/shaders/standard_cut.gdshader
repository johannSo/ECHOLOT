shader_type spatial;
render_mode fog_disabled, specular_occlusion_disabled, cull_disabled;
// Models with holes in their picture (glTF alphaMode MASK)
#define STD_CUT
#include "standard_body.gdshaderinc"
