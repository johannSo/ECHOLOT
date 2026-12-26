shader_type spatial;
render_mode unshaded, fog_disabled, shadows_disabled;
// Disc of the sun from src/render/sky.ts. Close up (uNear > 0) the surface of src/render/sun.ts: photosphere with spots,
// granulation, faculae at the rim, darkening of the rim by wavelength (SDO/HMI).
#include "globals.gdshaderinc"
#include "noise.gdshaderinc"
#include "world_map.gdshaderinc"
uniform sampler2D uPhotosphere : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D uFaculae : hint_default_black, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D uGranulation : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform float uB = 1.;        // luminance
uniform float uDim = 1.;      // like a filter for the sun, for large discs
uniform float uNearby = 0.;
uniform bool uSurface = false;
varying vec3 vL;
varying vec3 vN;
varying vec3 vP;

void vertex() {
	vL = VERTEX;
	vN = (MODEL_MATRIX * vec4(VERTEX, 0.)).xyz;
	vP = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz;
}

vec3 surface(vec3 d, float mu, vec2 dx, vec2 dy, vec2 uv) {
	float row = mapRow(textureQueryLod(uPhotosphere, uv).x, dx, dy, textureSize(uPhotosphere, 0));
	float ph = worldMap(uPhotosphere, uv, dx, dy, row).r * 1.06, fac = worldMap(uFaculae, uv, dx, dy, row).r;
	vec2 k = vec2(146., 73.), g = uv * k;
	float t = uTime * .012;
	vec2 w = vec2(vn2(g * 9. + t), vn2(g * 9. + 7. - t)) * .05;
	float a = textureGrad(uGranulation, g + w, dx * k, dy * k).r, b = textureGrad(uGranulation, g * 2.7 + w * 1.7 + t * .3, dx * k * 2.7, dy * k * 2.7).r;
	float gr = 1. + (mix(a, b, .35) - .72) * .85 * smoothstep(.12, .5, ph) * sqrt(mu + .05);
	float e = 1. - mu;
	vec3 c = vec3(1., .955, .885) * vec3(1. - .44 * e - .06 * e * e, 1. - .60 * e - .08 * e * e, 1. - .78 * e - .08 * e * e);
	c *= ph * mix(vec3(1., .62, .36), vec3(1.), smoothstep(.15, .9, ph)) * gr * (1. + fac * .9 * pow(e, 1.2));
	// Net of the supergranules, warm tint of the filter towards the rim
	float sn = vn3(d * 34. + vec3(0., t * .2, 0.)) * .6 + vn3(d * 71.) * .4;
	c *= 1. + (sn - .5) * .16 * uNearby * mu;
	return max(c * mix(vec3(1.), mix(vec3(1.10, .70, .27), vec3(1.10, .90, .55), pow(mu, .8)), uNearby), 0.);
}

void fragment() {
	vec3 d = normalize(vL);
	float mu = clamp(dot(normalize(vN), -normalize(vP)), 0., 1.);
	vec2 uv = vec2(atan(-d.z, d.x) / 6.2831853 + .5, .5 - asin(clamp(d.y, -1., 1.)) / 3.14159265), dx = dFdx(uv), dy = dFdy(uv);
	dx.x -= floor(dx.x + .5);
	dy.x -= floor(dy.x + .5);
	if (uSurface) ALBEDO = surface(d, mu, dx, dy, uv) * uB * uDim;
	else ALBEDO = vec3(1., .96, .9) * (1. - vec3(.42, .58, .78) * (1. - mu)) * uB;
}
