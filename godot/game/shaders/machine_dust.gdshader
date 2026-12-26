shader_type spatial;
render_mode fog_disabled, specular_occlusion_disabled;
// Metal of the prospectors under nine years of dust in the colour of the world (dusty in src/entities/schuerfer.ts): thick on
// whatever points up, and below, where wheels and hammer throw it up. Height and slope in the frame of the machine, the
// grain sits on the part. The rest is standard_body.gdshaderinc.
#include "standard.gdshaderinc"
#include "noise.gdshaderinc"
#include "turned.gdshaderinc"

uniform vec3 uRoot;       // where the machine stands in the scene
uniform vec4 uRootTurn;   // from the scene to the machine
uniform vec3 uDust;
varying vec3 vDustAt;
varying vec3 vDustNormal;
varying vec3 vDustGrain;

void vertex() {
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
	vDustGrain = VERTEX;
	vDustAt = turned(uRootTurn, (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uRoot);
	vDustNormal = turned(uRootTurn, mat3(MODEL_MATRIX) * NORMAL);
}

void fragment() {
	StdSurface s = stdRead(UV);
	float n = vn3(vDustGrain * 5.) * .5 + vn3(vDustGrain * 17.) * .3 + vn3(vDustGrain * 61.) * .2;
	float up = smoothstep(.25, .95, normalize(vDustNormal).y), low = 1. - smoothstep(.12, .72, vDustAt.y + (n - .5) * .35);
	float dust = clamp(max(up * .92, low * .8) * smoothstep(.12, .5, n + .22 * up + .15 * low) + .30 * n * n + .06, 0., .93);
	s.albedo = mix(s.albedo, uDust * (.86 + .28 * n), dust);
	s.roughness = mix(s.roughness, .97, dust);
	s.metal *= 1. - dust;

	ROUGHNESS = stdRoughness(s.roughness, NORMAL);
	NORMAL = stdNormal(s.normalMap, uNormalScale, TANGENT, BINORMAL, NORMAL, FRONT_FACING);
	METALLIC = s.metal;
	vAlbedo = s.albedo;
	float nv = clamp(dot(NORMAL, VIEW), 0., 1.);
	vec3 layer = stdMirrored(vec3(.04), stdDFG(ROUGHNESS, nv));
	vec3 mirror = stdBounce(stdSpecularOcclusion(nv, s.ao, ROUGHNESS), mix(vec3(.04), s.albedo, s.metal));
	ALBEDO = s.albedo * mix((1. - layer) * stdBounce(s.ao, s.albedo * (1. - s.metal)), mirror, s.metal);
	SPECULAR = .5 * sqrt(mirror.g);
	mat3 toScene = mat3(INV_VIEW_MATRIX);
	EMISSION = s.emissive + stdLamps(s.albedo, ROUGHNESS, s.metal, vRel, toScene * NORMAL, normalize(-vRel));
}

void light() {
	if (LIGHT_IS_DIRECTIONAL) SPECULAR_LIGHT += stdBRDF(vAlbedo, ROUGHNESS, METALLIC, NORMAL, VIEW, LIGHT, LIGHT_COLOR) * ATTENUATION;
}
