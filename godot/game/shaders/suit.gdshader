shader_type spatial;
render_mode fog_disabled, specular_occlusion_disabled;
// The suit. In first person everything above the ring of the neck is left out, and collar and shoulders right in front of the
// eye, which would stand in the picture like blades. The shadow stays complete.
#define STD_VERTEX
#define STD_SKIP vSeen > .5 && (vRest > uCutHeight || uCutHeight < 90. && length(VERTEX) < .36 + .05 * fract(52.98 * fract(dot(FRAGCOORD.xy, vec2(.0671, .00584)))))

uniform float uCutHeight = 99.;   // in the rest pose, m; 99 = nothing is left out
varying float vRest;
varying float vSeen;

#include "standard_body.gdshaderinc"

void vertex() {
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
	vRest = UV2.x;
	vSeen = IN_SHADOW_PASS ? 0. : 1.;
}
