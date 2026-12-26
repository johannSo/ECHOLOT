// Marks of the crew on a suit (src/crew/suit.ts, docs/CREW.md 12): bands on both upper arms, a band on the backpack, a fine line
// of light at the rim of the helmet. The suit stays greyish white. The number of dark rings in the band is the person, so that
// colour is never the only sign. The including file defines CREW_PART and has set vCrew and vCrewN.
#define CREW_PLAIN 0
#define CREW_FACE 1
#define CREW_SOFT 2
#define CREW_HARD 3

uniform vec3 crColor = vec3(1.);   // linear
uniform float crRings = 1.;        // 1 to 4
uniform float crLine = 0.;         // luminance of the line at the helmet
uniform float crFace = 0.;         // light of the ring on the face
uniform float crSeen = 1.;         // fading in and out
varying vec3 vCrew;                // position in the rest pose, axes of the figure, m
varying vec3 vCrewN;

// Fades in a raster: no transparent mesh that would have to be sorted
bool crewHidden(vec2 at) { return crSeen < .996 && fract(52.9829189 * fract(dot(at, vec2(.06711056, .00583715)))) >= crSeen; }

#if CREW_PART >= CREW_SOFT
float crewRing(float x, float w) { return smoothstep(w, w * .55, abs(x)); }

vec3 crewPaint(vec3 albedo) {
	vec3 q = vec3(abs(vCrew.x), vCrew.yz), A = vec3(.198, 1.44, .012), D = vec3(.149, -.241, -.029);
	float t = dot(q - A, D) / dot(D, D), r = length(q - A - D * t), w = max(fwidth(t), .004);
	float on = step(r, .14) * step(.2, q.x);
	float band = on * smoothstep(.30, .30 + w, t) * smoothstep(.66, .66 - w, t), dark = on * max(crewRing(t - .30, .022 + w * .5), crewRing(t - .66, .022 + w * .5));
	for (float i = 1.; i < crRings; i += 1.) dark = max(dark, band * crewRing(t - .30 - .36 * i / crRings, .018));
	float pack = step(.185, vCrew.z) * step(q.x, .27), y = vCrew.y - 1.335, v = max(fwidth(y), .0015);
	float pb = pack * smoothstep(-.045, -.045 + v, y) * smoothstep(.045, .045 - v, y);
	dark = max(dark, pack * max(crewRing(y + .045, .005 + v * .5), crewRing(y - .045, .005 + v * .5)));
	float l = clamp(dot(albedo, vec3(.3, .6, .1)) * 1.5, .35, 1.1);
	return mix(albedo, crColor * l * .92, max(band, pb) * .94) * (1. - .82 * dark);
}
#endif

// Light on top of the material's own
vec3 crewGlow(vec3 albedo) {
#if CREW_PART == CREW_HARD
	// Front edge of the ring of the visor: r 0.16, 2 cm further forward at the top than at the bottom
	vec2 e = vCrew.xy - vec2(0., 1.685);
	float r = length(e), d = length(vec2(r - .16, vCrew.z + .1185 + .011 * e.y / r)), w = max(fwidth(d), .0006);
	return crColor * crLine * smoothstep(.0065 + w, .0035, d);
#elif CREW_PART == CREW_FACE
	// A little light in the ring of the visor: one should see who sits beside one
	vec3 n = normalize(vCrewN), a = vec3(0., 1.80, -.17) - vCrew, b = vec3(0., 1.56, -.17) - vCrew;
	return albedo * vec3(1., .93, .84) * crFace * (max(0., dot(n, normalize(a))) * .72 + max(0., dot(n, normalize(b))) * .28) * smoothstep(1.5, 1.62, vCrew.y);
#else
	return vec3(0.);
#endif
}

#ifdef CREW_VERTEX
// Skinned points have moved already: suits bring their rest pose along, the face is carried back by its head.
#if CREW_PART == CREW_FACE
uniform vec4 crHeadTurn = vec4(0., 0., 0., 1.);
uniform vec3 crHeadPlace;
vec3 crewTurned(vec3 v) { return v + 2. * cross(crHeadTurn.xyz, cross(crHeadTurn.xyz, v) + crHeadTurn.w * v); }
#define CREW_REST vCrew = crewTurned(VERTEX) + crHeadPlace; vCrewN = crewTurned(NORMAL);
#elif CREW_PART >= CREW_SOFT
#define CREW_REST vCrew = CUSTOM0.xyz; vCrewN = NORMAL;
#else
#define CREW_REST vCrew = vec3(0.); vCrewN = NORMAL;
#endif
#endif
