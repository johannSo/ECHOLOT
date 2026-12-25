shader_type spatial;
render_mode fog_disabled, specular_occlusion_disabled, shadows_disabled;
// A display in the capsule; uPicture comes from Entities/Dive/CabinScreens
#define W_DRY
#define LAKE_GLOW
#include "lake.gdshaderinc"
uniform sampler2D uPicture : source_color, hint_default_black, filter_linear, repeat_disable;
varying vec2 vPlace;

void vertex() {
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
	vPlace = UV;
}

vec3 lakeGlow(StdSurface s, vec3 wL) { return texture(uPicture, vPlace).rgb * .55; }
#define LAKE_VERTEX
#include "water_body.gdshaderinc"
