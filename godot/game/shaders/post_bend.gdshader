shader_type spatial;
render_mode fog_disabled, specular_occlusion_disabled;
// A post while it is set up or taken down (pose in src/game/posts.ts). Tested on the CPU as PostShape.Bend. The normals keep
// the direction of the model at rest, as in the browser version.
#define STD_VERTEX
#include "standard_body.gdshaderinc"
#include "antenna_fold.gdshaderinc"

uniform int uKind;          // 0 antenna, 1 post, 2 mast
uniform float uLegs = 1.;   // 0 folded … 1 set
uniform float uTube = 1.;   // 0 pushed together … 1 pulled out

vec3 bend(vec3 p) {
	if (uKind == 0) {
		vec3 n = vec3(0., 1., 0.);
		foldAntenna(p, n, 1. - uTube, 1. - uLegs);
		return p;
	}
	if (uKind == 2) return p.y > .13 ? vec3(p.x, .13 + (p.y - .13) * (.22 + .78 * uTube), p.z) : p;
	float y = p.y, r = length(p.xz), q = r;
	if (y < 1.03 && r > .045 && abs(r - .07 - (1.02 - y) * .553) < .09) {
		// The legs swing around their joint at the head.
		float fold = .46 * (1. - uLegs), c = cos(fold), n = sin(fold), u = r - .07, w = y - 1.02;
		q = .07 + u * c + w * n;
		y = 1.02 + w * c - u * n;
	} else if (y > 1.3) {
		y = 1.3 + (y - 1.3) * (.2 + .8 * uTube);
		if (r > .04) q = r * (.2 + .8 * uTube);
	}
	return vec3(p.xz * (r > 0. ? q / r : 1.), y).xzy;
}

void vertex() {
	VERTEX = bend(VERTEX);
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
}
