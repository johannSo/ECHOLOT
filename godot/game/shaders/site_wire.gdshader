shader_type spatial;
render_mode fog_disabled, specular_occlusion_disabled, depth_draw_never;
// Thin wires: never narrower than a pixel but transparent to the same degree, otherwise they fall apart into dots.
#include "standard.gdshaderinc"

const float RADIUS = .009;
varying float vFine;

void vertex() {
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
	float pixel = 2. / abs(PROJECTION_MATRIX[1][1]) / VIEWPORT_SIZE.y, width = max(RADIUS, pixel * length(vRel) * .75);
	VERTEX += NORMAL * (width - RADIUS);
	vFine = RADIUS / width;
}

void fragment() {
	ROUGHNESS = stdRoughness(uRoughness, NORMAL);
	METALLIC = uMetalness;
	ALBEDO = vAlbedo = uColor.rgb;
	SPECULAR = .5;
	EMISSION = stdLamps(uColor.rgb, ROUGHNESS, uMetalness, vRel, mat3(INV_VIEW_MATRIX) * NORMAL, normalize(-vRel));
	ALPHA = vFine;
}

void light() {
	if (LIGHT_IS_DIRECTIONAL) SPECULAR_LIGHT += stdBRDF(vAlbedo, ROUGHNESS, METALLIC, NORMAL, VIEW, LIGHT, LIGHT_COLOR) * ATTENUATION;
}
