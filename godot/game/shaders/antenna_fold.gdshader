shader_type spatial;
render_mode fog_disabled, specular_occlusion_disabled;
// The antenna of the Moon while it is carried: foldAntenna in src/entities/antenna.ts. Four arms swing to the mast, three legs
// to the plate. Joints as distance from the mast and height, angle when folded (rad).
#define STD_VERTEX
#include "standard_body.gdshaderinc"

uniform float uFold = 1.;   // 0 open … 1 folded

// Direction of the arm or leg a point belongs to
vec2 nearest(vec2 p, int count, float first, float step1) {
	vec2 best = vec2(1., 0.);
	float most = -9.;
	for (int i = 0; i < count; i++) {
		float a = radians(first + step1 * float(i));
		vec2 d = vec2(cos(a), sin(a));
		if (dot(p, d) > most) {
			most = dot(p, d);
			best = d;
		}
	}
	return best;
}

void vertex() {
	float r = length(VERTEX.xz), y = VERTEX.y;
	bool arm = y > .95 && r > .088 && (y > 1.42 || r > .3), moves = arm || !(y > .6 || r < .04);
	if (moves) {
		vec2 dir = arm ? nearest(VERTEX.xz, 4, 45., 90.) : nearest(VERTEX.xz, 3, -90., 120.);
		float u = dot(VERTEX.xz, dir), w = VERTEX.z * dir.x - VERTEX.x * dir.y;
		// Plate and cable stay.
		if (arm || abs(w) <= .055 && abs(u - .03 - (.62 - y) * .627) <= .065) {
			vec3 joint = arm ? vec3(.07, 1.76, .876) : vec3(.03, .62, .223);
			float t = joint.z * uFold, c = cos(t), s = sin(t), du = u - joint.x, dy = y - joint.y, out1 = joint.x + du * c + dy * s;
			VERTEX = vec3(out1 * dir.x - w * dir.y, joint.y - du * s + dy * c, out1 * dir.y + w * dir.x);
			float nu = dot(NORMAL.xz, dir), nw = NORMAL.z * dir.x - NORMAL.x * dir.y, m = nu * c + NORMAL.y * s;
			NORMAL = vec3(m * dir.x - nw * dir.y, NORMAL.y * c - nu * s, m * dir.y + nw * dir.x);
		}
	}
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
}
