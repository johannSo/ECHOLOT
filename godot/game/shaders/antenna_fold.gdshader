shader_type spatial;
render_mode fog_disabled, specular_occlusion_disabled;
// The antenna of the Moon while it is carried.
#define STD_VERTEX
#include "standard_body.gdshaderinc"
#include "antenna_fold.gdshaderinc"

uniform float uFold = 1.;   // 0 open … 1 folded

void vertex() {
	vec3 p = VERTEX, n = NORMAL;
	foldAntenna(p, n, uFold, uFold);
	VERTEX = p;
	NORMAL = n;
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
}
