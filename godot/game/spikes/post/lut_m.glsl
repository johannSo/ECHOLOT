#[compute]
#version 450
// M_FRAG of src/render/atmosphere.ts: multiple scattering.
#include "common.glslinc"
layout(local_size_x = 8, local_size_y = 8) in;
layout(set = 0, binding = 1, rgba16f) writeonly uniform image2D oImg;
layout(set = 0, binding = 2) uniform sampler2D uTlut;
vec3 sunT(float r, float mu) { float s = sqrt(max(0., 1. - (uRg / r) * (uRg / r))); return textureLod(uTlut, tUv(r, mu), 0.).rgb * smoothstep(-.012, .012, mu + s); }
void main() {
	vec2 uv = (vec2(gl_GlobalInvocationID.xy) + .5) / vec2(imageSize(oImg));
	float cs = uv.x * 2. - 1.; vec3 sd = vec3(sqrt(max(0., 1. - cs * cs)), cs, 0.); float r = uRg + max(.0005, min(.9995, uv.y)) * (uRt - uRg);
	vec3 ro = vec3(0., r, 0.), L2 = vec3(0.), f = vec3(0.); const int SQ = 8;
	for (int i = 0; i < SQ; i++) for (int j = 0; j < SQ; j++) {
		float th = PI * (float(i) + .5) / float(SQ), ph = acos(1. - 2. * (float(j) + .5) / float(SQ)); vec3 rd = vec3(cos(2. * th) * sin(ph), cos(ph), sin(2. * th) * sin(ph));
		float tg = raySph(ro, rd, uRg), tt = raySph(ro, rd, uRt), tm = tg > 0. ? tg : tt; vec3 th3 = vec3(1.), l = vec3(0.), lf = vec3(0.); const int N = 20; float dt = tm / float(N);
		for (int k = 0; k < N; k++) {
			vec3 p = ro + rd * (float(k) + .3) * dt; float pr = length(p); vec3 sr, sm, ex; medium(max(0., pr - uRg), sr, sm, ex);
			vec3 st = exp(-ex * dt), sc = sr + sm, T = sunT(pr, dot(p, sd) / pr), e = max(ex, vec3(1e-12));
			lf += th3 * (sc - sc * st) / e; l += th3 * (sc * T / (4. * PI) - sc * T / (4. * PI) * st) / e; th3 *= st;
		}
		if (tg > 0.) { vec3 p = ro + rd * tg; float mu = dot(normalize(p), sd); l += th3 * sunT(uRg, mu) * max(0., mu) * uGroundW.rgb / PI; }
		L2 += l; f += lf;
	}
	L2 /= float(SQ * SQ); f /= float(SQ * SQ);
	imageStore(oImg, ivec2(gl_GlobalInvocationID.xy), vec4(L2 / (1. - min(f, vec3(.985))), 1.));
}
