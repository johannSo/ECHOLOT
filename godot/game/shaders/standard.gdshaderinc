// Body of the shaders for models: what three.js (r188) does with a MeshStandardMaterial, with our sun and our two lamps.
// Light from the surroundings comes from Godot (radiance of the sky in Render/EnvSky, scaled like env.ts).
// Render/ModelMaterials chooses between the variants standard*.gdshader, which only differ in render modes and STD_ defines.
// Materials with effects of their own include this file, copy the body of standard_body.gdshaderinc and change the surface there.
// STD_LIGHT_ONLY leaves out the surface: only light on materials that have a surface of their own (flesh.gdshaderinc).
#include "globals.gdshaderinc"

#ifndef STD_LIGHT_ONLY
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
uniform float uMirrorGain = 1.;     // envMapIntensity: brighter reflections of the surroundings

varying vec3 vRel;      // position in scene axes, camera at 0
varying vec3 vAlbedo;   // true colour of the surface for light(); ALBEDO carries the occlusion for the light from the surroundings

struct StdSurface { vec3 albedo; float alpha; float roughness; float metal; float ao; vec3 emissive; vec3 normalMap; };
#endif

float stdPow5(float x) { float y = x * x; return y * y * x; }

// Share of the light a rough surface mirrors: colour at normal incidence * x + y. Fit by Karis, as in three.js before the table.
vec2 stdDFG(float roughness, float nv) {
	vec4 r = roughness * vec4(-1., -.0275, -.572, .022) + vec4(1., .0425, 1.04, -.04);
	float a = min(r.x * r.x, exp2(-9.28 * nv)) * r.x + r.y;
	return vec2(-1.04, 1.04) * a + r.zw;
}

// Single and multiple scattering of the mirroring layer together (computeMultiscattering)
vec3 stdMirrored(vec3 f0, vec2 dfg) {
	vec3 once = f0 * dfg.x + dfg.y;
	float lost = 1. - dfg.x - dfg.y;
	vec3 mean = f0 + (1. - f0) * .047619;
	return once + once * mean / (1. - lost * mean) * lost;
}

// Occlusion with light bouncing between bright walls (computeMultiBounceOcclusion)
vec3 stdBounce(float open, vec3 albedo) {
	vec3 a = 2.0404 * albedo - .3324, b = -4.7951 * albedo + .6417, c = 2.7552 * albedo + .6903;
	return max(vec3(open), ((open * a + b) * open + c) * open);
}

float stdSpecularOcclusion(float nv, float ao, float roughness) {
	return clamp(pow(nv + ao, exp2(-16. * roughness - 1.)) - 1. + ao, 0., 1.);
}

// Outgoing radiance for an irradiance from direction L (all in the same space), GGX and Lambert as in three.js.
// mirror scales the mirrored part alone.
vec3 stdLit(vec3 albedo, float roughness, float metal, vec3 N, vec3 V, vec3 L, vec3 irradiance, float mirror) {
	float nl = clamp(dot(N, L), 0., 1.);
	if (nl <= 0.) return vec3(0.);
	vec3 H = normalize(L + V);
	float nv = clamp(dot(N, V), 0., 1.), nh = clamp(dot(N, H), 0., 1.), vh = clamp(dot(V, H), 0., 1.);
	float a = roughness * roughness, a2 = a * a;
	float g = nl * sqrt(a2 + (1. - a2) * nv * nv) + nv * sqrt(a2 + (1. - a2) * nl * nl);
	float d = nh * nh * (a2 - 1.) + 1.;
	float grazing = stdPow5(1. - vh);
	vec3 f0 = mix(vec3(.04), albedo, metal);
	vec2 dfg = stdDFG(roughness, nv);
	vec3 specular = (f0 + (1. - f0) * grazing) * (.5 / max(g, 1e-6)) * (a2 / (ECHO_PI * d * d));
	specular *= 1. + f0 * (1. / (dfg.x + dfg.y) - 1.);
	vec3 diffuse = albedo * ((1. - metal) / ECHO_PI * (1. - .04 - .96 * grazing));
	return (diffuse + specular * mirror) * irradiance * nl;
}

vec3 stdBRDF(vec3 albedo, float roughness, float metal, vec3 N, vec3 V, vec3 L, vec3 irradiance) {
	return stdLit(albedo, roughness, metal, N, V, L, irradiance, 1.);
}

// Light from all around, given by the caller: irradiance / pi and radiance of the mirrored direction
vec3 stdSurroundings(vec3 albedo, float roughness, float metal, float nv, vec3 diffuse, vec3 mirrored) {
	vec2 dfg = stdDFG(roughness, nv);
	vec3 layer = stdMirrored(vec3(.04), dfg);
	return diffuse * albedo * (1. - metal) * (1. - layer) + mirrored * mix(layer, stdMirrored(albedo, dfg), metal);
}

// Irradiance of lamp i on models: three's SpotLight, whose cone and falloff differ slightly from lampIrradiance
vec3 stdLamp(int i, vec3 p, out vec3 L) {
	vec3 d = (i == 0 ? uLampPos0 : uLampPos1) - p;
	float r2 = max(dot(d, d), .01);
	L = d / sqrt(r2);
	vec2 cone = i == 0 ? uLampCos0 : uLampCos1;
	return (i == 0 ? uLampCol0 : uLampCol1) * (smoothstep(cone.y, cone.x, dot(-L, i == 0 ? uLampDir0 : uLampDir1)) / r2);
}

// Both lamps on a surface at vRel; N and V in scene axes
vec3 stdLamps(vec3 albedo, float roughness, float metal, vec3 p, vec3 N, vec3 V) {
	vec3 c = vec3(0.), L;
	for (int i = 0; i < 2; i++) {
		vec3 light = stdLamp(i, p, L);
		if (light.x + light.y + light.z > 0.) c += stdBRDF(albedo, roughness, metal, N, V, L, light);
	}
	return c;
}

#ifndef STD_LIGHT_ONLY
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
#endif

// Rough where the normal changes from pixel to pixel, as three.js does against sparkling edges
float stdRoughness(float roughness, vec3 normal) {
	vec3 dn = max(abs(dFdx(normal)), abs(dFdy(normal)));
	return min(max(roughness, .045) + max(max(dn.x, dn.y), dn.z), 1.);
}

// Normal from a map that only keeps x and y (BC5)
vec3 stdNormal(vec3 map, float scale, vec3 tangent, vec3 binormal, vec3 normal, bool front) {
	vec2 xy = map.xy * 2. - 1.;
	float z = sqrt(max(0., 1. - dot(xy, xy)));
	xy *= front ? scale : -scale;
	return normalize(tangent * xy.x + binormal * xy.y + normal * z);
}
