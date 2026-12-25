// Vertex part of src/render/rocks.ts, shared by picture and shadow. Needs uPlanet from globals.gdshaderinc.
// All variants lie one after the other as loose triangles in one texture; VERTEX_ID and the variant choose the point.
uniform sampler2D uVtx : filter_nearest, repeat_disable;         // two texels per point: position, u · normal, v
uniform int uTris = 20;                                          // triangles per variant
uniform vec3 uShift;                                             // from the camera to the place the rows refer to
uniform sampler2DArray uRows : filter_nearest, repeat_disable;   // three texels per rock, see core/World/RockField.cs
instance uniform int uBase = 0;

vec4 rockRow(int index, int texel) {
	int row = uBase + index;
	return texelFetch(uRows, ivec3(texel, row & 255, row >> 8), 0);
}

vec3 qrot(vec4 q, vec3 v) { return v + 2. * cross(q.xyz, cross(q.xyz, v) + q.w * v); }

// p = point in the model and u, n = normal in the model and v. up = up at the rock. Returns the position relative to the camera.
vec3 rockPoint(int id, vec4 a, vec4 turn, vec4 c, out vec4 p, out vec4 n, out vec3 up) {
	int k = (int(c.x + .5) * uTris * 3 + id) * 2;
	ivec2 t = ivec2(k & 1023, k >> 10);
	p = texelFetch(uVtx, t, 0);
	n = texelFetch(uVtx, t + ivec2(1, 0), 0);
	vec3 centre = a.xyz + uShift;
	float f = 1. - smoothstep(.78, 1., length(centre) / c.w);   // shrinks away at the end of its range
	up = normalize(centre - uPlanet.xyz);
	// Distant ground is coarser: rocks sit a little deeper, otherwise they float at the horizon.
	return centre + qrot(turn, p.xyz) * a.w * f - up * ((1. - f) * a.w * .12 + min(max(length(centre) - 60., 0.) * .0014, a.w * .5));
}
