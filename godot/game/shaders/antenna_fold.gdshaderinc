// The antenna of the Moon folded together: foldAntenna in src/entities/antenna.ts. Four arms swing to the mast, three legs to
// the plate. Joints as distance from the mast and height, angle when folded (rad). Tested on the CPU as PostShape.Fold.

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

// arms, legs: 0 = open … 1 = at the mast. The normal turns with its part.
void foldAntenna(inout vec3 p, inout vec3 n, float arms, float legs) {
	float r = length(p.xz), y = p.y;
	bool arm = y > .95 && r > .088 && (y > 1.42 || r > .3);
	if (!arm && (y > .6 || r < .04)) return;
	vec2 dir = arm ? nearest(p.xz, 4, 45., 90.) : nearest(p.xz, 3, -90., 120.);
	float u = dot(p.xz, dir), w = p.z * dir.x - p.x * dir.y;
	// Plate and cable stay.
	if (!arm && (abs(w) > .055 || abs(u - .03 - (.62 - y) * .627) > .065)) return;
	vec3 joint = arm ? vec3(.07, 1.76, .876) : vec3(.03, .62, .223);
	float t = joint.z * (arm ? arms : legs), c = cos(t), s = sin(t), du = u - joint.x, dy = y - joint.y, out1 = joint.x + du * c + dy * s;
	p = vec3(out1 * dir.x - w * dir.y, joint.y - du * s + dy * c, out1 * dir.y + w * dir.x);
	float nu = dot(n.xz, dir), nw = n.z * dir.x - n.x * dir.y, m = nu * c + n.y * s;
	n = vec3(m * dir.x - nw * dir.y, n.y * c - nu * s, m * dir.y + nw * dir.x);
}
