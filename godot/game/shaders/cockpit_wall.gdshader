shader_type spatial;
render_mode fog_disabled, ambient_light_disabled;
// Walls, desk and fittings of the cabin. Light comes from the sun through the six panes (computed exactly), from the sky through
// the windows, from flood lights and screens. How much of the last three arrives was baked into a map: r windows, g flood
// lights, b screens. The alpha of the colour map holds the lit lettering.
#include "standard.gdshaderinc"
#include "cockpit.gdshaderinc"

uniform sampler2D uOcclusionMap : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec4 cpTurn = vec4(0., 0., 0., 1.);   // rotation from scene axes to cabin axes
uniform vec3 cpPlace;        // origin of the cabin, relative to the camera
uniform vec3 cpSun;          // direction to the sun in cabin axes
uniform vec3 cpFlood;
uniform vec3 cpScreen;
uniform vec3 cpLegend;
uniform vec3 cpBounce;       // sunlight scattered inside
uniform vec3 cpSky;          // irradiance from the direction of the canopy
uniform float cpSunMirror = 1.;   // cloth mirrors the sun less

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
