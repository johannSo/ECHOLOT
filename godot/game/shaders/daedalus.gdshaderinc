// Materials of the Daedalus station: the standard model shader with FOIL = creases in the golden foil,
// or RACK = the lamp inside the cabinet of the receiver (finish() in src/entities/sites/daedalus.ts).
#include "standard.gdshaderinc"

#ifdef FOIL
uniform sampler2D uWrinkles : filter_linear_mipmap_anisotropic, repeat_enable;   // slope of the creases
varying vec3 vOp;
varying vec3 vOn;
varying float vFoil;    // for light(): how much of this pixel is foil
varying vec3 vSmooth;   // normal without the creases
#endif
#ifdef RACK
uniform float uRack = 0.;     // strength of the lamp
// From scene axes to the axes of the station, row by row: a matrix would cost the C# side an allocation per frame.
uniform vec4 uStationX = vec4(1., 0., 0., 0.);
uniform vec4 uStationY = vec4(0., 1., 0., 0.);
uniform vec4 uStationZ = vec4(0., 0., 1., 0.);
vec3 toStation(vec4 v) { return vec3(dot(uStationX, v), dot(uStationY, v), dot(uStationZ, v)); }
varying vec3 vRack;
#endif

void vertex() {
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
#ifdef FOIL
	vOp = VERTEX;
	vOn = NORMAL;
#endif
#ifdef RACK
	vRack = toStation(vec4(vRel + uScene, 1.));
#endif
}

void fragment() {
	StdSurface s = stdRead(UV);
	vec3 flatNormal = NORMAL;
	ROUGHNESS = stdRoughness(s.roughness, NORMAL);
	NORMAL = stdNormal(s.normalMap, uNormalScale, TANGENT, BINORMAL, NORMAL, FRONT_FACING);
	METALLIC = s.metal;
	vAlbedo = s.albedo;
#ifdef FOIL
	// Creases from a tile laid over the axes of the model
	vFoil = smoothstep(.12, .25, s.albedo.r - s.albedo.b);
	vSmooth = flatNormal;
	vec3 a = abs(vOn);
	bool ax = a.x > a.y && a.x > a.z, ay = !ax && a.y > a.z;
	vec2 w = texture(uWrinkles, (ax ? vOp.zy : ay ? vOp.xz : vOp.xy) / .9).rg * 2. - 1.;
	vec3 g = ax ? vec3(0., w.y, w.x) : ay ? vec3(w.x, 0., w.y) : vec3(w, 0.);
	NORMAL = normalize(NORMAL - mat3(VIEW_MATRIX) * mat3(MODEL_MATRIX) * g * (.55 * vFoil));
#endif

	// As in standard_body.gdshaderinc
	float nv = clamp(dot(NORMAL, VIEW), 0., 1.);
	vec3 layer = stdMirrored(vec3(.04), stdDFG(ROUGHNESS, nv));
	vec3 mirror = stdBounce(stdSpecularOcclusion(nv, s.ao, ROUGHNESS), mix(vec3(.04), s.albedo, s.metal));
	ALBEDO = s.albedo * mix((1. - layer) * stdBounce(s.ao, s.albedo * (1. - s.metal)), mirror, s.metal);
	SPECULAR = .5 * sqrt(mirror.g);
	vec3 N = mat3(INV_VIEW_MATRIX) * NORMAL;
	EMISSION = stdLamps(s.albedo, ROUGHNESS, s.metal, vRel, N, normalize(-vRel));
#ifdef RACK
	// A strip of light at the top of the frame that only lights the inside
	if (uRack > 0.) {
		vec3 p = vRack, k = 1. - smoothstep(vec3(.455, .47, .18), vec3(.50, .52, .215), abs(p - vec3(0., 1.36, 1.70)));
		vec3 l = vec3(clamp(p.x, -.33, .33), 1.80, 1.86) - p;
		float d2 = dot(l, l), toLamp = dot(toStation(vec4(N, 0.)), normalize(l));
		EMISSION += s.albedo * vec3(1., .87, .68) * (uRack * k.x * k.y * k.z * s.ao * max(0., toLamp * .8 + .2) / (.12 + d2));
	}
#endif
}

void light() {
	vec3 sun = LIGHT_COLOR * (LIGHT_IS_DIRECTIONAL ? ATTENUATION : 0.);
#ifdef FOIL
	// Grazing light counts by the smooth shape, otherwise the shadowed side sparkles.
	sun *= mix(1., smoothstep(.02, .18, dot(vSmooth, LIGHT)), vFoil);
#endif
	SPECULAR_LIGHT += stdBRDF(vAlbedo, ROUGHNESS, METALLIC, NORMAL, VIEW, LIGHT, sun);
}
