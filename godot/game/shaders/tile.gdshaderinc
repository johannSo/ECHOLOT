// TERRAIN_VERT_PARS of src/render/terrain.ts: where the points of a tile lie. Shared by picture and shadow.
uniform sampler2DArray uPos : filter_nearest, repeat_disable;    // per layer 35 x 35 points relative to the centre of the tile, and height
uniform sampler2DArray uRows : filter_nearest, repeat_disable;   // per tile some texels, see core/World/TileTree.Draw.cs
instance uniform int uBase = 0;                                  // first row of this draw call

vec4 tileRow(int index, int texel) {
	int row = uBase + index;
	return texelFetch(uRows, ivec3(texel, row & 255, row >> 8), 0);
}

// 0…1: how far a point has moved to the mesh of twice the width. d = distance, s = scale.
float morphOf(float d, float s) { return clamp((d / s - 1.42) / .5, 0., 1.); }

// Geomorphing: odd points glide onto the edge of the mesh of twice the width before that (or the parent tile) takes over.
// off = centre of the tile relative to the camera and its layer, st = mesh width. Returns the height; rel is relative to the camera.
float tilePoint(ivec2 g, vec4 off, float scale, int st, out vec3 rel, out vec2 grid) {
	int layer = int(off.w + .5);
	vec4 P = texelFetch(uPos, ivec3(g, layer), 0);
	grid = clamp(vec2(g) - 1., 0., 32.);
	bool skirt = g.x == 0 || g.y == 0 || g.x == 34 || g.y == 34;
	float m = morphOf(length(off.xyz + P.xyz), scale);
	ivec2 od = ivec2(int(grid.x) & st, int(grid.y) & st);
	if (!skirt && m > 0. && od.x + od.y > 0) {
		vec4 A = texelFetch(uPos, ivec3(g - od, layer), 0), B = texelFetch(uPos, ivec3(g + od, layer), 0);
		P = mix(P, (A + B) * .5, m);
	}
	rel = off.xyz + P.xyz;
	return P.w;
}
