// GAS_FIELD of src/render/gas.ts: field of structure of the clouds, the same on the globe and in the volume, so that nothing
// jumps during the descent. Three scales. core/World/GasField.cs has the same functions for the processor.
uniform sampler2D uTurb : hint_default_black, filter_linear_mipmap_anisotropic, repeat_enable;   // threads of the flow
uniform sampler2D uCld : hint_default_black, filter_linear_mipmap_anisotropic, repeat_enable;    // heaps of cloud
uniform vec3 uTN;      // tiles around the equator
uniform vec3 uTA;      // width of a tile by its height
uniform vec3 uAmp;
uniform float uShear;
uniform float uJets;
uniform float uT;      // slow drift

// L: brightness of the blurred map, times two
vec2 gasShift(vec2 uv, float L) {
	float lat = (.5 - uv.y) * 3.14159265;
	float j = sin(lat * uJets + .6) + .6 * sin(lat * uJets * 1.73 + 2.);
	return vec2(L * uShear * .6 + j * .35, L * uShear * .34);
}
vec2 gasQ(int i, vec2 uv, vec2 sh) {
	float n = uTN[i], a = uTA[i], follow = i == 0 ? .35 : i == 1 ? 1. : 2.4;
	float jt = sh.x * follow, drift = sh.x * uT * (i == 0 ? .2 : i == 1 ? 1. : 4.9);
	return vec2(uv.x * n + jt + drift, uv.y * n * .5 * a + sh.y * follow);
}
