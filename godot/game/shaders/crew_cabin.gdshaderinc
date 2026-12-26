// Cloth and skin of the people in the cabin (person() in src/entities/cockpitScreens.ts). The same light as on the walls, only
// computed instead of baked: flood lights from above, screens from the front below, sky through the panes, sun exactly through the
// windows. CREW_PART says what it is; CREW_NOBODY = seats, which neither fade nor carry marks.
#include "standard.gdshaderinc"
#include "cockpit_light.gdshaderinc"
#ifndef CREW_NOBODY
#define CREW_VERTEX
#include "crew_suit.gdshaderinc"
#endif

void vertex() {
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
	vCabin = cpToCabin(vRel - cpPlace);
#ifndef CREW_NOBODY
	CREW_REST
#endif
}

void fragment() {
	StdSurface s = stdRead(UV);
	s.albedo *= COLOR.rgb;
	s.alpha *= COLOR.a;
#ifndef CREW_NOBODY
	if (crewHidden(FRAGCOORD.xy)) discard;
#if CREW_PART == CREW_HARD
	// The backpack is stowed while they sit.
	if (vCrew.z > .144 && vCrew.y > .98 && length(vCrew - vec3(0., 1.685, 0.)) > .205) discard;
#endif
#if CREW_PART >= CREW_SOFT
	s.albedo = crewPaint(s.albedo);
#endif
	s.emissive += crewGlow(s.albedo);
#endif
	float roughness = stdRoughness(s.roughness, NORMAL);
	ROUGHNESS = roughness;
	NORMAL = stdNormal(s.normalMap, uNormalScale, TANGENT, BINORMAL, NORMAL, FRONT_FACING);
	METALLIC = s.metal;
	vAlbedo = s.albedo;
	ALBEDO = s.albedo;
	vec3 side = mat3(INV_VIEW_MATRIX) * NORMAL, V = normalize(-vRel);
	vec3 N = cpToCabin(side), D = vec3(clamp(vCabin.x, -.6, .6), -.34, -.74) - vCabin;
	float up = .5 + .5 * N.y, screens = max(0., dot(N, normalize(D)) * .8 + .2) / (.55 + dot(D, D) * 1.6), flood = .05 + .30 * up * up + .05 * max(0., N.z);
	float window = (.10 + .24 * max(0., dot(N, normalize(vec3(0., .55, -.83))))) * (1. - smoothstep(.1, 1.7, vCabin.z));
	vec3 diffuse = window * (cpSky * 1.15 + cpBounce * 1.6) / ECHO_PI + flood * cpFlood + screens * .8 * cpScreen;
	// The browser version mirrors 12 % of the sky around the ship; here that share comes from the direction of the canopy.
	vec3 mirrored = cpSky / ECHO_PI * .12 + cpFlood * .10 + cpScreen * screens * .5 + cpSky * .05;
	vec3 c = stdSurroundings(s.albedo, roughness, s.metal, clamp(dot(side, V), 0., 1.), diffuse * s.ao, mirrored * s.ao);
	vec3 lamps = stdLamps(s.albedo, roughness, s.metal, vRel, side, V);
	if (lamps.x + lamps.y + lamps.z > 0.) c += lamps * cpWindow(vCabin);
	EMISSION = s.emissive + c;
#ifdef STD_BLEND
	ALPHA = s.alpha;
#endif
}

void light() {
	if (LIGHT_IS_DIRECTIONAL && ATTENUATION > 0.) {
		float w = cpWindow(vCabin);
		if (w > 0.) SPECULAR_LIGHT += stdLit(vAlbedo, ROUGHNESS, METALLIC, NORMAL, VIEW, LIGHT, LIGHT_COLOR, 1.) * (w * ATTENUATION);
	}
}
