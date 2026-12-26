shader_type spatial;
render_mode fog_disabled, ambient_light_disabled;
// Walls, desk and fittings of the cabin. Light comes from the sun through the six panes (computed exactly), from the sky through
// the windows, from flood lights and screens. How much of the last three arrives was baked into a map: r windows, g flood
// lights, b screens. The alpha of the colour map holds the lit lettering.
#include "standard.gdshaderinc"
#include "cockpit.gdshaderinc"
#include "cockpit_light.gdshaderinc"

uniform sampler2D uOcclusionMap : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 cpLegend;
uniform float cpSunMirror = 1.;   // cloth mirrors the sun less

void vertex() {
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
	vCabin = cpToCabin(vRel - cpPlace);
	if (IN_SHADOW_PASS && !cabinCasts(PROJECTION_MATRIX)) VERTEX = vec3(0.);
}

void fragment() {
	StdSurface s = stdRead(UV);
	float lettering = clamp((1. - s.alpha) * 1.34, 0., 1.);
	vec3 paint = s.albedo;
	s.albedo *= COLOR.rgb;
	float roughness = stdRoughness(s.roughness, NORMAL);
	ROUGHNESS = roughness;
	NORMAL = stdNormal(s.normalMap, uNormalScale, TANGENT, BINORMAL, NORMAL, FRONT_FACING);
	METALLIC = s.metal;
	vAlbedo = s.albedo;
	ALBEDO = s.albedo;
	mat3 toScene = mat3(INV_VIEW_MATRIX);
	vec3 N = toScene * NORMAL, V = normalize(-vRel);

	vec3 baked = texture(uOcclusionMap, UV2).rgb;
	baked *= baked;
	vec3 diffuse = baked.r * (cpSky * 1.15 + cpBounce) / ECHO_PI + baked.g * cpFlood + baked.b * cpScreen;
	// Mirrored: strips of flood light above, the desk with its screens, the window in front
	vec3 r = cpToCabin(reflect(-V, N));
	float side = (abs(r.x) - .5) / (.10 + .45 * roughness), low = (r.y + .15) / (.07 + .4 * roughness);
	float strips = exp(-side * side) * smoothstep(.1, .55, r.y) + .7 * exp(-low * low) * (1. - smoothstep(-.5, .1, r.z));
	float window = smoothstep(-.45, -.05, r.y) * (1. - smoothstep(-.05, .6, r.z));
	vec3 mirrored = cpFlood * (baked.g * .55 + .05 + strips * (1. - .65 * roughness) * (.15 + baked.g)) + cpScreen * baked.b * .5
		+ (cpSky / ECHO_PI + cpBounce * .12) * (baked.r * .7 + window * min(1., baked.r * 3. + .12) * (1. - .5 * roughness) * .8);

	vec3 c = stdSurroundings(s.albedo, roughness, s.metal, clamp(dot(N, V), 0., 1.), diffuse, mirrored) + cpLegend * lettering * paint;
	vec3 lamps = stdLamps(s.albedo, roughness, s.metal, vRel, N, V);
	if (lamps.x + lamps.y + lamps.z > 0.) c += lamps * cpWindow(vCabin);
	EMISSION = c;
}

void light() {
	if (LIGHT_IS_DIRECTIONAL && ATTENUATION > 0.) {
		float w = cpWindow(vCabin);
		if (w > 0.) SPECULAR_LIGHT += stdLit(vAlbedo, ROUGHNESS, METALLIC, NORMAL, VIEW, LIGHT, LIGHT_COLOR, cpSunMirror) * (w * ATTENUATION);
	}
}
