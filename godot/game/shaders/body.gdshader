shader_type spatial;
render_mode unshaded, fog_disabled, shadows_disabled;
// F of src/render/bodies.ts: distant body as a ball with a colour map, eclipse and light from its parent.
#include "world_map.gdshaderinc"
uniform sampler2D uMap : source_color, hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 uTint = vec3(1.);   // mean colour until the map is there
uniform vec3 uToSun;
uniform vec3 uE;
uniform float uLunar;            // 1: scatters like dust (bright towards the edge, opposition surge)
uniform vec4 uOcc;               // parent body relative to the camera, radius (0 = none)
uniform vec4 uParent;            // direction to the parent, share of light from it
uniform vec3 uParentC;
varying vec3 vN;
varying vec3 vP;
varying vec3 vL;

void vertex() {
	vL = normalize(VERTEX);
	vN = normalize((MODEL_MATRIX * vec4(VERTEX, 0.)).xyz);
	vP = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz;
}

void fragment() {
	vec3 d = normalize(vL), N = normalize(vN), V = normalize(-vP);
	vec2 uv = vec2(atan(-d.z, d.x) / 6.2831853 + .5, .5 - asin(clamp(d.y, -1., 1.)) / 3.14159265);
	vec2 dx = dFdx(uv), dy = dFdy(uv);
	dx.x -= floor(dx.x + .5);
	dy.x -= floor(dy.x + .5);
	vec3 a = worldMap(uMap, uv, dx, dy, mapRow(textureQueryLod(uMap, uv).x, dx, dy, textureSize(uMap, 0))).rgb * uTint;
	float nl = max(0., dot(N, uToSun)), nv = max(.03, dot(N, V)), g = acos(clamp(dot(uToSun, V), -1., 1.));
	float surge = 1. + .75 / (1. + tan(min(g, 3.) * .5) / .07);
	float f = mix(nl, 2. * nl / (nl + nv) * .62 * surge * mix(1., .72, g / 3.1416), uLunar);
	float lit = 1.;
	if (uOcc.w > 0.) {
		vec3 o = uOcc.xyz - vP;
		float t = dot(o, uToSun);
		if (t > 0.) lit = smoothstep(uOcc.w * .985, uOcc.w * 1.01, length(o - uToSun * t));
	}
	ALBEDO = a / 3.14159 * (uE * f * lit + uParentC * max(0., dot(N, uParent.xyz)) * uParent.w);
}
