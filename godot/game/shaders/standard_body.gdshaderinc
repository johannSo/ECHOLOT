// The same for all variants of standard.gdshader: STD_BLEND = transparent, STD_CUT = holes where alpha is below uCut.
// For shaders that only move points or leave some out: STD_VERTEX = has a vertex() of its own (which sets vRel),
// STD_SKIP = condition under which a pixel is left out, STD_PAINT = changes the surface s before it is lit. STD_EMIT = light that comes on top, may read s.
#include "standard.gdshaderinc"

#ifdef STD_CUT
uniform float uCut = .5;
#endif

#ifndef STD_VERTEX
void vertex() {
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
}
#endif

void fragment() {
#ifdef STD_SKIP
	if (STD_SKIP) discard;
#endif
	StdSurface s = stdRead(UV);
	s.albedo *= COLOR.rgb;
	s.alpha *= COLOR.a;
#ifdef STD_PAINT
	STD_PAINT;
#endif
#ifdef STD_CUT
	if (s.alpha < uCut) discard;
#endif
	ROUGHNESS = stdRoughness(s.roughness, NORMAL);
	NORMAL = stdNormal(s.normalMap, uNormalScale, TANGENT, BINORMAL, NORMAL, FRONT_FACING);
	METALLIC = s.metal;
	vAlbedo = s.albedo;

	// Godot adds the light from the surroundings: ambient * ALBEDO * (1 - METALLIC) + radiance * mirrored share of ALBEDO or
	// SPECULAR. Occlusion and the energy that the mirroring layer keeps go into ALBEDO and SPECULAR, as three.js does it.
	float nv = clamp(dot(NORMAL, VIEW), 0., 1.);
	vec3 layer = stdMirrored(vec3(.04), stdDFG(ROUGHNESS, nv));
	vec3 mirror = stdBounce(stdSpecularOcclusion(nv, s.ao, ROUGHNESS), mix(vec3(.04), s.albedo, s.metal));
	ALBEDO = s.albedo * mix((1. - layer) * stdBounce(s.ao, s.albedo * (1. - s.metal)), mirror, s.metal);
	SPECULAR = .5 * sqrt(mirror.g);

#ifdef STD_EMIT
	s.emissive += STD_EMIT;
#endif
	mat3 toScene = mat3(INV_VIEW_MATRIX);
	EMISSION = s.emissive + stdLamps(s.albedo, ROUGHNESS, s.metal, vRel, toScene * NORMAL, normalize(-vRel));
#ifdef STD_BLEND
	ALPHA = s.alpha;
#endif
}

// LIGHT_COLOR and not uSunColor: it is the same light times RenderHost.SunLit, the shadow of distant mountains on models.
void light() {
	if (LIGHT_IS_DIRECTIONAL) SPECULAR_LIGHT += stdBRDF(vAlbedo, ROUGHNESS, METALLIC, NORMAL, VIEW, LIGHT, LIGHT_COLOR) * ATTENUATION;
}
