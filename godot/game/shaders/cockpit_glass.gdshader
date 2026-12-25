shader_type spatial;
render_mode fog_disabled, ambient_light_disabled, depth_draw_never;
// Panes: fine scratches that light up as arcs around the sun, dust, smears that take a little light away. glass() in
// src/entities/ship/cockpit.ts. The dirt only gets bright against the light.
#include "standard.gdshaderinc"

uniform vec3 cgHeat = vec3(0.);
uniform vec3 cpSky;          // irradiance from the direction of the canopy, stands for the reflected surroundings

varying vec3 vPane;

float cgHash(vec2 p) {
	p = fract(p * vec2(.1031, .11369));
	p += dot(p, p.yx + 19.19);
	return fract(p.x * p.y);
}
// One straight scratch per cell; visible where it lies across the direction to the sun
float cgScratch(vec2 p, vec2 s, float k) {
	vec2 cell = floor(p), f = fract(p) - .5;
	float a = cgHash(cell) * 6.2832;
	vec2 d = vec2(cos(a), sin(a)), o = vec2(cgHash(cell + 7.1), cgHash(cell + 3.7)) - .5;
	float along = dot(f, d), x = dot(f - o * .5, vec2(-d.y, d.x)) + .06 * along * along, w = max(fwidth(x), .012);
	float across = pow(max(0., 1. - abs(dot(d, s))), k);
	return (1. - smoothstep(0., w, abs(x))) * (1. - smoothstep(.25, .5, abs(along))) * across * min(1., .012 / w * 1.8);
}

void vertex() {
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
	vPane = VERTEX;
}

void fragment() {
	StdSurface s = stdRead(UV);
	float dirt = s.alpha;
	ROUGHNESS = stdRoughness(s.roughness, NORMAL);
	METALLIC = 0.;
	vAlbedo = s.albedo * .06;
	ALBEDO = vAlbedo;

	vec3 V = normalize(vRel);
	float c = max(dot(V, uSunDir), 0.);
	vec2 p = vec2(atan(vPane.x, -vPane.z), vPane.y / length(vPane.xz));
	vec3 around = uSunDir - V * dot(uSunDir, V);
	// Screen axes: Vulkan counts rows downwards, the sign cancels out because both derivatives turn with it
	vec2 onScreen = vec2(dot(around, normalize(dFdx(vRel))), dot(around, normalize(dFdy(vRel))));
	vec2 towards = normalize(onScreen.x * normalize(dFdx(p) + 1e-9) + onScreen.y * normalize(dFdy(p) + 1e-9) + 1e-6);
	float scratches = cgScratch(p * 26., towards, 9.) + cgScratch(p * 41. + 5.3, towards, 14.) * .8 + cgScratch(p * 73. + 1.7, towards, 20.) * .6;
	float halo = (pow(c, 24.) * .35 + pow(c, 220.) * 1.2) * smoothstep(.80, .95, c);
	float dust = step(.992, cgHash(floor(p * 210.))) * .06;
	float haze = pow(c, 10.) * .0012 + pow(c, 60.) * .012;
	vec3 glow = uSunColor * (scratches * halo * .16 + dust * pow(c, 5.) * .35 + haze + dirt * (pow(c, 14.) * .02 + pow(c, 80.) * .05)) + cgHeat * .02;
	vec3 around3 = cpSky * (.3 / ECHO_PI);
	EMISSION = glow + stdSurroundings(vAlbedo, ROUGHNESS, 0., clamp(dot(NORMAL, VIEW), 0., 1.), around3, around3);
	ALPHA = dirt * .10;
}

void light() {
	if (LIGHT_IS_DIRECTIONAL) SPECULAR_LIGHT += stdBRDF(vAlbedo, ROUGHNESS, 0., NORMAL, VIEW, LIGHT, LIGHT_COLOR) * ATTENUATION;
}
