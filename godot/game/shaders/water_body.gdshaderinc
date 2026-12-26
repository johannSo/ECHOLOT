// standard_body.gdshaderinc for everything in the lake (waterize in src/entities/dive/water.ts, on top of three's
// MeshStandardMaterial): six lights instead of the sun, dimmed on their way to the surface and from there to the eye.
// A shader may define before including this file:
//   LAKE_VERTEX   has a vertex() of its own, which sets vRel
//   LAKE_PAINT    has void lakePaint(inout StdSurface s, vec3 wL): changes the surface
//   LAKE_GLOW     has vec3 lakeGlow(StdSurface s, vec3 wL): light of its own
//   LAKE_SSS      vec3, light that enters the material and comes back, whatever the angle
//   LAKE_SHADOW   shadows of the lamps fall on it
//   STD_BLEND     transparent            W_DRY   inside the cabin: no water on the way
// Comes after lake.gdshaderinc and these functions.
#ifdef LAKE_SHADOW
#include "lake_shadow.gdshaderinc"
#endif
#ifndef LAKE_VERTEX
void vertex() {
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
}
#endif

// Normal from a map without tangents of the mesh: getTangentFrame of three.js. All in scene axes, v to the eye.
vec3 lakeNormal(vec3 map, vec2 uv, vec3 N, vec3 v, float side) {
	vec2 xy = map.xy * 2. - 1.;
	float z = sqrt(max(0., 1. - dot(xy, xy)));
	vec3 q0 = dFdx(vRel), q1 = dFdy(vRel);
	vec2 a = dFdx(uv), b = dFdy(uv);
	float hand = dot(cross(q0, q1), v) < 0. ? -side : side;   // dFdy runs downwards or upwards, depending on the renderer
	vec3 q1p = cross(q1, N), q0p = cross(N, q0), T = q1p * a.x + q0p * b.x, B = q1p * a.y + q0p * b.y;
	float d = max(dot(T, T), dot(B, B));
	if (d <= 0.) return N;
	xy *= uNormalScale * hand * inversesqrt(d);
	xy.y = -xy.y;   // v runs downwards
	return normalize(T * xy.x + B * xy.y + N * z);
}

void fragment() {
	vec3 v = normalize(-vRel), wL = vRel + wCamera();
	StdSurface s = stdRead(UV);
	s.albedo *= COLOR.rgb;
	s.alpha *= COLOR.a;
#ifdef LAKE_PAINT
	lakePaint(s, wL);
#endif
	mat3 toScene = mat3(INV_VIEW_MATRIX);
	ROUGHNESS = stdRoughness(s.roughness, NORMAL);
	METALLIC = s.metal;
	vec3 flat_ = toScene * NORMAL, N = lakeNormal(s.normalMap, UV, flat_, v, FRONT_FACING ? 1. : -1.);
	NORMAL = N * toScene;

	vec3 lit = s.emissive;
#ifdef LAKE_GLOW
	lit += lakeGlow(s, wL);
#endif
	for (int i = 0; i < W_LIGHTS; i++) {
		vec3 L, light = wLight(i, vRel, L);
		if (light.r + light.g + light.b <= 1e-6) continue;
#ifdef LAKE_SHADOW
		if (i < 2) light *= lakeShadow(i, vRel, flat_, FRAGCOORD.xy);
#endif
		lit += stdBRDF(s.albedo, ROUGHNESS, s.metal, N, v, L, light);
#ifdef LAKE_SSS
		lit += light * s.albedo * LAKE_SSS;
#endif
	}
#ifdef W_DRY
	const vec3 keep = vec3(1.);
#else
	vec3 keep = exp(-W_EXT * length(vRel));
#endif
	// Light from the surroundings, see standard_body.gdshaderinc
	float nv = clamp(dot(N, v), 0., 1.);
	vec3 layer = stdMirrored(vec3(.04), stdDFG(ROUGHNESS, nv));
	vec3 mirror = stdBounce(stdSpecularOcclusion(nv, s.ao, ROUGHNESS), mix(vec3(.04), s.albedo, s.metal));
	ALBEDO = s.albedo * mix((1. - layer) * stdBounce(s.ao, s.albedo * (1. - s.metal)), mirror, s.metal) * keep;
	SPECULAR = .5 * sqrt(mirror.g * keep.g);
	EMISSION = lit * keep;
#ifdef STD_BLEND
	ALPHA = s.alpha;
#endif
}

// There is no sun below the ice.
void light() {
}
