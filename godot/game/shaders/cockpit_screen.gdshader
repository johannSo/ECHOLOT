shader_type spatial;
render_mode fog_disabled, ambient_light_disabled;
// Glass of a display. Four samples of a finer mip level make the lettering sharper than plain filtering.
#include "standard.gdshaderinc"

uniform sampler2D uPicture : source_color, hint_default_black, filter_linear_mipmap_anisotropic, repeat_disable;

void vertex() {
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
}

void fragment() {
	ROUGHNESS = stdRoughness(uRoughness, NORMAL);
	METALLIC = 0.;
	vAlbedo = uColor.rgb;
	ALBEDO = uColor.rgb;
	vec2 a = dFdx(UV), b = dFdy(UV);
	vec3 c = texture(uPicture, UV + a * .125 + b * .375, -1.).rgb + texture(uPicture, UV - a * .125 - b * .375, -1.).rgb
		+ texture(uPicture, UV + a * .375 - b * .125, -1.).rgb + texture(uPicture, UV - a * .375 + b * .125, -1.).rgb;
	EMISSION = uEmissive * .25 * c;
}

void light() {
	if (LIGHT_IS_DIRECTIONAL) SPECULAR_LIGHT += stdBRDF(vAlbedo, ROUGHNESS, METALLIC, NORMAL, VIEW, LIGHT, LIGHT_COLOR) * ATTENUATION;
}
