shader_type spatial;
render_mode blend_mul, depth_draw_never, ambient_light_disabled, specular_disabled, fog_disabled, cull_disabled;
// Old wheel tracks on the ground: rutMaterial in src/entities/sites/common.ts.
#include "globals.gdshaderinc"
#include "noise.gdshaderinc"
#include "ground_mark.gdshaderinc"

uniform sampler2D uC : filter_linear_mipmap_anisotropic, repeat_enable;   // coverage in alpha
uniform sampler2D uN : filter_linear_mipmap_anisotropic, repeat_enable;
uniform float uStrength = 1.;
uniform float uLunar = 1.;

varying vec3 vRel;
varying vec3 vN;
varying vec3 vT;
varying float vK;

void vertex() {
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
	vN = mat3(MODEL_MATRIX) * NORMAL;
	vT = mat3(MODEL_MATRIX) * vec3(CUSTOM0.x, 0., CUSTOM0.y);
	vK = CUSTOM0.z;
	POSITION = markPosition(PROJECTION_MATRIX * MODELVIEW_MATRIX * vec4(VERTEX, 1.), length(vRel), .03, .008);
}

void fragment() {
	float dist = length(vRel);
	vec3 V = -vRel / dist, N0 = normalize(vN), T = normalize(vT - N0 * dot(vT, N0)), B = cross(T, N0);
	float wear = vn2(UV * vec2(1.3, .9) + 3.) * .6 + vn2(UV * vec2(5., 3.7)) * .4;
	float a = texture(uC, UV).a * uStrength * vK * smoothstep(.12, .5, wear);
	if (a < .004) discard;
	float far = 1. - smoothstep(18., 60., dist);
	vec2 nt = (texture(uN, UV).xy * 2. - 1.) * 1.7 * (.4 + .6 * far);
	vec3 N = normalize(T * nt.x - B * nt.y + N0);

	vec3 am = uAmbSky * .8 + uAmbGround * .2, S = uSunColor / ECHO_PI * (dot(N0, uSunDir) > -.05 ? 1. : 0.);
	vFlat = am;
	vLit = am * .92;
	vFlatSun = S * markShade(N0, uSunDir, V, uLunar, 0.);
	vLitSun = S * markShade(N, uSunDir, V, uLunar, 0.);
	for (int i = 0; i < 2; i++) {
		vec3 L, lamp = lampIrradiance(i, vRel, L) / ECHO_PI;
		vFlat += lamp * markShade(N0, L, V, uLunar, 0.);
		vLit += lamp * markShade(N, L, V, uLunar, 0.);
	}
	float dark = mix(.80, .70, wear);
	vMark = vec3(dark, 2.4 * dark, a);
	vHalo = vec3(1.);
	EMISSION = markRatio(0.);
}

void light() {
	if (LIGHT_IS_DIRECTIONAL) SPECULAR_LIGHT += markRatio(ATTENUATION) - markRatio(0.);
}
