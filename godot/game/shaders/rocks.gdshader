shader_type spatial;
render_mode ambient_light_disabled, specular_disabled, fog_disabled, skip_vertex_transform, cull_back;
// Scattered rocks (src/render/rocks.ts). The look of the ground comes from Render/Terrain under the same names.
#include "surf.gdshaderinc"
#include "noise.gdshaderinc"
#include "world_map.gdshaderinc"
#include "rock_point.gdshaderinc"

uniform sampler2D uCol : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D uOrm : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D uNor : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D uMap : source_color, filter_linear_mipmap, repeat_enable;
uniform float uMapGain = 1.;
uniform float uMean = .15;   // mean brightness of uCol
uniform float uFlat = 0.;    // share of flat facets; the furthest mesh has no textures
uniform vec4 uR;             // tint towards the ground, dust, brightness
uniform vec4 uTint;
uniform vec4 uL1;
uniform vec4 uL2;
uniform vec3 uCast = vec3(1.);
uniform vec3 uBright;
uniform vec3 uDark;

varying vec3 vRel;
varying vec3 vN;
varying vec2 vUv;
varying vec3 vUp;
varying float vY;
varying flat vec3 vI;   // variant, brightness of the ground, random number
varying vec3 vSun;      // from fragment() to light()

void vertex() {
	vec4 a = rockRow(INSTANCE_ID, 0), turn = rockRow(INSTANCE_ID, 1), c = rockRow(INSTANCE_ID, 2), p, n;
	vec3 up;
	vRel = rockPoint(VERTEX_ID, a, turn, c, p, n, up);
	vUp = up;
	vN = qrot(turn, n.xyz);
	vUv = vec2(p.w, n.w);
	vY = p.y;
	vI = c.xyz;
	NORMAL = mat3(VIEW_MATRIX) * normalize(vN);
	VERTEX = mat3(VIEW_MATRIX) * vRel;
}

void fragment() {
	vec3 V = normalize(-vRel), up = normalize(vUp), N = normalize(vN), qx = dFdx(vRel), qy = dFdy(vRel);
	float dist = length(vRel);
	vec3 fd = normalize(cross(qx, qy));
	float hand = dot(fd, V) < 0. ? -1. : 1.;   // the picture may run upwards or downwards
	N = normalize(mix(N, fd * hand, uFlat));
	vec3 t;
	vec4 orm = vec4(1., .95, 0., 1.);
	if (uFlat < .1) {
		t = texture(uCol, vUv).rgb;
		orm = texture(uOrm, vUv);
		vec3 m;
		m.xy = texture(uNor, vUv).xy * 2. - 1.;
		m.z = sqrt(max(0., 1. - dot(m.xy, m.xy)));
		vec2 s0 = dFdx(vUv), s1 = dFdy(vUv);
		vec3 q1p = cross(qy, N), q0p = cross(N, qx), T = q1p * s0.x + q0p * s1.x, B = q1p * s0.y + q0p * s1.y;
		float d = max(dot(T, T), dot(B, B));
		if (d > 0.) {
			d = inversesqrt(d) * hand;
			N = normalize(T * m.x * d + B * m.y * d + N * max(m.z, .2));
		}
	} else {
		t = vec3(uMean) * (.75 + .5 * h12(vI.xz * 91.7));
	}
	vec2 uv = vec2(atan(-up.z, up.x) / 6.28318530718 + .5, .5 - asin(clamp(up.y, -1., 1.)) / ECHO_PI);
	vec3 g = worldMapLod(uMap, uv, 0.).rgb * uMapGain;
	g = mix(g, uTint.rgb, uTint.a * sstep(6000., 60., dist)) * brightness(clamp(vI.y, -1., 1.), uBright, uDark);
	const vec3 third = vec3(.3333);
	vec3 alb = mix(t * uR.z, g * dot(t, third) / uMean * uR.z, uR.x) * (.82 + .36 * vI.z);
	// Dust on top, a wedge of dust at the foot
	float n2 = vn2(vUv * 46. + vI.z * 37.), du = uR.y * smoothstep(.55, .95, dot(N, up) + (n2 - .5) * .5), ft = sstep(.17, .02, vY + (n2 - .5) * .10);
	alb = mix(alb, g, clamp(max(du * .75, ft), 0., 1.)) * uCast;
	N = normalize(mix(N, up, ft * .55));

	float sh = mix(1., smoothstep(-.12, .12, dot(normalize(vN), uSunDir)), sstep(.4, .1, vY));
	if (sh > 0.) sh *= farShadow(vRel, up, 0.);
	sh *= smoothstep(-.09, 0., dot(up, uSunDir) + .045);
	vec4 M = vec4(uL1.x * .75, clamp(uL1.y * orm.g, .12, 1.), uL1.z * (1. - du), uL2.z * .7);
	vSun = surfBRDF(alb, N, V, uSunDir, M) * uSunColor * sh;
	float ao = orm.r * mix(.45, 1., smoothstep(0., .32, vY));
	vec3 col = alb / ECHO_PI * (uAmbSky * skyVis(N, up) + uAmbGround * (.09 + .4 * (1. - dot(N, up)))) * ao * (1. + M.w * vec3(-.05, -.02, .17));
	for (int i = 0; i < 2; i++) {
		vec3 L, light = lampIrradiance(i, vRel, L);
		if (light.r + light.g + light.b > 0.) col += surfBRDF(alb, N, V, L, M) * light;
	}
	ALBEDO = vec3(0.);
	SPECULAR = 0.;
	ROUGHNESS = 1.;
	EMISSION = col;
}

void light() {
	if (LIGHT_IS_DIRECTIONAL) SPECULAR_LIGHT += vSun * ATTENUATION;
}
