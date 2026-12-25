shader_type spatial;
render_mode fog_disabled;
// Opaque models. Copy this file for materials with effects of their own and change the surface between stdRead and the light.
#include "standard.gdshaderinc"

void vertex() {
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz;
}

void fragment() {
	StdSurface s = stdRead(UV);
	ALBEDO = s.albedo;
	METALLIC = s.metal;
	NORMAL_MAP = s.normalMap;
	NORMAL_MAP_DEPTH = uNormalScale;
	AO = s.ao;
	// Rough where the normal changes from pixel to pixel, as three.js does against sparkling edges.
	vec3 dn = max(abs(dFdx(NORMAL)), abs(dFdy(NORMAL)));
	ROUGHNESS = min(max(s.roughness, .0525) + max(max(dn.x, dn.y), dn.z), 1.);

	// The normal map is applied after fragment(); the lamps need the bent normal here.
	vec3 nm = s.normalMap * 2. - 1.;
	nm.xy *= uNormalScale;
	nm.z = sqrt(max(0., 1. - dot(nm.xy, nm.xy)));
	vec3 n = normalize(TANGENT * nm.x + BINORMAL * nm.y + NORMAL * nm.z);
	vec3 N = mat3(INV_VIEW_MATRIX) * n, V = normalize(-vRel), L, c = s.emissive;
	for (int i = 0; i < 2; i++) {
		vec3 light = lampIrradiance(i, vRel, L);
		if (light.x + light.y + light.z > 0.) c += stdBRDF(s.albedo, ROUGHNESS, s.metal, N, V, L, light);
	}
	EMISSION = c;
	// Weights with black: they only take light away from what Godot reads from the surroundings.
	float nv = clamp(dot(N, V), 0., 1.);
	IRRADIANCE = vec4(0., 0., 0., stdSkin(ROUGHNESS, nv) * (1. - s.metal));
	RADIANCE = vec4(0., 0., 0., 1. - stdReflectionOcclusion(nv, s.ao, ROUGHNESS));
}

void light() {
	if (LIGHT_IS_DIRECTIONAL) SPECULAR_LIGHT += stdBRDF(ALBEDO, ROUGHNESS, METALLIC, NORMAL, VIEW, LIGHT, uSunColor) * ATTENUATION;
}
