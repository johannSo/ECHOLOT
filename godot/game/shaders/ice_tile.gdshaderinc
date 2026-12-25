// Lays a tile of ice on the large shape of the ceiling (Ceiling.bake in src/entities/dive/ceiling.ts, which bent the points
// on the processor). core/World/Lake/IceTile.cs has the same in C# (Bend), makes the picture (Pack) and is tested against the browser version.
uniform sampler2DArray uShape : filter_nearest, repeat_disable;   // heights and way, two layers per tile, four corners per cell
const vec2 WRECK = vec2(120., -914.);   // DiveLayout.Nereus
instance uniform vec4 uTile;   // first layer; flattened at the wreck (0 or 1); middle of the tile, local x and z

varying float vRoute;   // how near the way of the story is; bendTile returns it

float tileSample(int layer, vec2 p) {
	vec2 u = (p + 30.) / 2. + 1.;
	ivec2 cell = clamp(ivec2(floor(u)), ivec2(0), ivec2(31));
	vec2 f = u - vec2(cell);
	vec4 h = texelFetch(uShape, ivec3(cell, layer), 0);
	return mix(mix(h.x, h.y, f.x), mix(h.z, h.w, f.x), f.y);
}

float bendTile(inout vec3 p, inout vec3 n) {
	int layer = int(uTile.x + .5);
	float flat_ = 1.;
	if (uTile.y > .5) flat_ = .18 + .82 * smoothstep(3.4, 10., length(p.xz + uTile.zw - WRECK));
	vec2 slope = vec2(tileSample(layer, p.xz + vec2(.7, 0.)) - tileSample(layer, p.xz - vec2(.7, 0.)),
		tileSample(layer, p.xz + vec2(0., .7)) - tileSample(layer, p.xz - vec2(0., .7))) / 1.4;
	float up = n.y / flat_;
	n = normalize(vec3(n.x - slope.x * up, up, n.z - slope.y * up));
	float route = tileSample(layer + 1, p.xz);
	p = vec3(p.x * 1.003, p.y * flat_ + tileSample(layer, p.xz), p.z * 1.003);
	return route;
}
