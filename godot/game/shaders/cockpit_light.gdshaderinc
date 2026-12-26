// Light in the cabin, the same for its walls (cockpit_wall.gdshader) and for the people in it (crew_cabin.gdshaderinc).
// Written by Entities/Ship/CockpitRig.cs.
uniform vec4 cpTurn = vec4(0., 0., 0., 1.);   // rotation from scene axes to cabin axes
uniform vec3 cpPlace;        // origin of the cabin, relative to the camera
uniform vec3 cpSun;          // direction to the sun in cabin axes
uniform vec3 cpFlood;
uniform vec3 cpScreen;
uniform vec3 cpBounce;       // sunlight scattered inside
uniform vec3 cpSky;          // irradiance from the direction of the canopy

varying vec3 vCabin;

// Panes: normal outwards and distance; four edges each, pointing inwards (tools/ship/canopy.json)
const vec4 cpPane[6] = {
	vec4(-0.84758, 0.42142, -0.32250, 1.13835),
	vec4(-0.55762, 0.50942, -0.65540, 0.99014),
	vec4(0.00000, 0.55063, -0.83475, 0.87914),
	vec4(0.55763, 0.50940, -0.65541, 0.99014),
	vec4(0.84759, 0.42141, -0.32250, 1.13835),
	vec4(0.00000, 0.99472, -0.10265, 0.56231)
};
const vec4 cpEdge[24] = {
	vec4(0.28877, -0.14358, -0.94657, -0.68364),
	vec4(-0.42984, -0.90160, -0.04846, 0.00680),
	vec4(-0.46529, -0.29797, 0.83350, 0.12990),
	vec4(0.39387, 0.90686, 0.14987, -0.95816),
	vec4(0.78992, 0.08299, -0.60757, -0.51167),
	vec4(-0.39081, -0.85768, -0.33414, 0.06732),
	vec4(-0.82213, -0.22981, 0.52085, -0.05147),
	vec4(0.33010, 0.86052, 0.38800, -1.06411),
	vec4(0.99341, -0.09567, -0.06311, -0.41276),
	vec4(0.00000, -0.83475, -0.55063, 0.05292),
	vec4(-0.99341, -0.09567, -0.06311, -0.41276),
	vec4(0.00000, 0.83475, 0.55063, -1.07394),
	vec4(0.82213, -0.22982, 0.52085, -0.05148),
	vec4(0.39080, -0.85769, -0.33413, 0.06731),
	vec4(-0.78992, 0.08299, -0.60757, -0.51167),
	vec4(-0.33009, 0.86053, 0.38799, -1.06410),
	vec4(0.46529, -0.29797, 0.83350, 0.12990),
	vec4(0.42983, -0.90161, -0.04846, 0.00679),
	vec4(-0.28878, -0.14358, -0.94657, -0.68364),
	vec4(-0.39386, 0.90687, 0.14987, -0.95814),
	vec4(1.00000, 0.00000, 0.00000, -0.46000),
	vec4(0.00000, -0.10265, -0.99472, -0.27920),
	vec4(-1.00000, 0.00000, 0.00000, -0.46000),
	vec4(0.00000, 0.10265, 0.99472, -0.47478)
};

vec3 cpToCabin(vec3 v) { return v + 2. * cross(cpTurn.xyz, cross(cpTurn.xyz, v) + cpTurn.w * v); }

// Share of the sunlight that comes through the panes to p
float cpWindow(vec3 p) {
	float w = 0.;
	for (int i = 0; i < 6; i++) {
		float c = dot(cpPane[i].xyz, cpSun);
		if (c <= .01) continue;
		float t = (cpPane[i].w - dot(cpPane[i].xyz, p)) / c;
		if (t < -.02) continue;
		vec3 q = p + cpSun * t;
		float inside = 9.;
		for (int k = 0; k < 4; k++) inside = min(inside, dot(cpEdge[i * 4 + k].xyz, q) - cpEdge[i * 4 + k].w);
		float soft = .004 + .006 * max(t, 0.);
		w = max(w, smoothstep(-soft, soft, inside) * mix(.55, .88, smoothstep(.05, .5, c)));
	}
	return w;
}
