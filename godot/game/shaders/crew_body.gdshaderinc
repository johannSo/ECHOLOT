// Somebody of the crew outside: the material of the model with fading, marks and small lights. CREW_PART says what it is.
#define CREW_VERTEX
#include "crew_suit.gdshaderinc"

uniform float uCutHeight = 99.;   // own suit in first person, see suit.gdshader
varying float vRest;
varying float vSeen;

#define STD_VERTEX
#define STD_SKIP crewHidden(FRAGCOORD.xy) || vSeen > .5 && (vRest > uCutHeight || uCutHeight < 90. && length(VERTEX) < .36 + .05 * fract(52.98 * fract(dot(FRAGCOORD.xy, vec2(.0671, .00584)))))
#if CREW_PART >= CREW_SOFT
#define STD_PAINT s.albedo = crewPaint(s.albedo)
#endif
#define STD_EMIT crewGlow(s.albedo)
#include "standard_body.gdshaderinc"

void vertex() {
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
	CREW_REST
	vRest = CREW_PART >= CREW_SOFT ? UV2.x : 0.;
	vSeen = IN_SHADOW_PASS ? 0. : 1.;
}
