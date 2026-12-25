// Body of the shader for models: what three.js' MeshStandardMaterial does, with our sun and our two lamps.
// Light from the surroundings comes from Godot (radiance of the sky in Render/EnvSky, scaled like env.ts).
// Materials with effects of their own copy standard.gdshader and change the surface there.
#include "globals.gdshaderinc"

uniform vec4 uColor = vec4(1.);
uniform sampler2D uAlbedoMap : source_color, hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D uOrmMap : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;    // r occlusion, g roughness, b metal
uniform sampler2D uNormalMap : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D uEmissiveMap : source_color, hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 uEmissive = vec3(0.);   // linear, absolute luminance
uniform float uRoughness = 1.;
uniform float uMetalness = 0.;
uniform float uNormalScale = 1.;
uniform float uAoStrength = 1.;

varying vec3 vRel;   // position in scene axes, camera at 0

struct StdSurface { vec3 albedo; float alpha; float roughness; float metal; float ao; vec3 emissive; vec3 normalMap; };

float stdPow5(float x) { float y = x * x; return y * y * x; }

// Outgoing radiance for an irradiance from direction L (all in the same space), GGX and Lambert as in three.js.
vec3 stdBRDF(vec3 albedo, float roughness, float metal, vec3 N, vec3 V, vec3 L, vec3 irradiance) {
	float nl = clamp(dot(N, L), 0., 1.);
	if (nl <= 0.) return vec3(0.);
	vec3 H = normalize(L + V);
	float nv = clamp(dot(N, V), 0., 1.), nh = clamp(dot(N, H), 0., 1.), vh = clamp(dot(V, H), 0., 1.);
	float a = roughness * roughness, a2 = a * a;
	float g = nl * sqrt(a2 + (1. - a2) * nv * nv) + nv * sqrt(a2 + (1. - a2) * nl * nl);
	float d = nh * nh * (a2 - 1.) + 1.;
	vec3 f0 = mix(vec3(.04), albedo, metal);
	vec3 F = f0 + (1. - f0) * stdPow5(1. - vh);
	vec3 specular = F * (.5 / max(g, 1e-6)) * (a2 / (ECHO_PI * d * d));
	return (albedo * (1. - metal) / ECHO_PI + specular) * irradiance * nl;
}

// Share of even light from all sides that a surface without metal reflects at its skin (Karis' fit). three.js takes it from the
// diffuse light; Godot does not.
float stdSkin(float roughness, float nv) {
	vec4 r = roughness * vec4(-1., -.0275, -.572, .022) + vec4(1., .0425, 1.04, -.04);
	float a = min(r.x * r.x, exp2(-9.28 * nv)) * r.x + r.y;
	return clamp(.04 * (-1.04 * a + r.z) + 1.04 * a + r.w, 0., 1.);
}
// How much of the reflected surroundings an occlusion map leaves, as in three.js.
float stdReflectionOcclusion(float nv, float ao, float roughness) {
	return clamp(pow(nv + ao, exp2(-16. * roughness - 1.)) - 1. + ao, 0., 1.);
}

StdSurface stdRead(vec2 uv) {
	StdSurface s;
	vec4 c = texture(uAlbedoMap, uv) * uColor;
	vec3 orm = texture(uOrmMap, uv).rgb;
	s.albedo = c.rgb;
	s.alpha = c.a;
	s.ao = mix(1., orm.r, uAoStrength);
	s.roughness = orm.g * uRoughness;
	s.metal = orm.b * uMetalness;
	s.emissive = texture(uEmissiveMap, uv).rgb * uEmissive;
	s.normalMap = texture(uNormalMap, uv).rgb;
	return s;
}
