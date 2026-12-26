// Maps of a whole world repeat around the equator but end at the poles. A sampler of the engine repeats in both directions or
// in none, so the poles have to be kept apart here: otherwise the blurred levels mix the south pole with the north pole.

// A given level. Near a pole each of the two levels that are mixed ends at the middle of its own last row, as a clamping sampler
// does it; one margin for both would jump where the level changes and draw an edge around the pole.
vec4 worldMapLod(sampler2D map, vec2 uv, float lod) {
	float level = floor(max(lod, 0.)), rows = float(textureSize(map, 0).y), a = min(.5, .5 * exp2(level) / rows), b = min(.5, a * 2.);
	if (min(uv.y, 1. - uv.y) >= b) return textureLod(map, uv, lod);
	return mix(textureLod(map, vec2(uv.x, clamp(uv.y, a, 1. - a)), level), textureLod(map, vec2(uv.x, clamp(uv.y, b, 1. - b)), level + 1.), max(lod, 0.) - level);
}
// Height of a row of the level that the sampler takes, as logarithm and in units of the map; one answer serves maps of every
// size. lod: from textureQueryLod for the map with this size, because only the graphics card knows what its anisotropic
// filter does. It takes the seam of the map for a jump; there the derivatives give the better answer.
float mapRow(float lod, vec2 dx, vec2 dy, ivec2 size) {
	float most = log2(max(max(length(dx * vec2(size)), length(dy * vec2(size))), 1.));
	return min(lod, most) - log2(float(size.y));
}
// Within three rows of a pole without the anisotropic filter, which would reach across it; up to six rows both are mixed, or an
// edge shows where one takes over from the other.
vec4 worldMap(sampler2D map, vec2 uv, vec2 dx, vec2 dy, float row) {
	float height = float(textureSize(map, 0).y), lod = max(row + log2(height), 0.);
	float share = smoothstep(3., 6., min(uv.y, 1. - uv.y) * height * exp2(-ceil(lod)));
	if (share == 1.) return textureGrad(map, uv, dx, dy);
	vec4 plain = worldMapLod(map, uv, lod);
	return share == 0. ? plain : mix(plain, textureGrad(map, uv, dx, dy), share);
}
