#[compute]
#version 450
// M_FRAG of src/render/atmosphere.ts: light that was scattered more than once.
#include "common.glslinc"
#include "air.glslinc"
layout(local_size_x = 8, local_size_y = 8) in;
layout(set = 0, binding = 1, rgba16f) writeonly uniform image2D oImg;
layout(set = 0, binding = 2) uniform sampler2D uTlut;
#include "air_lut.glslinc"
void main() {
	vec2 uv = (vec2(gl_GlobalInvocationID.xy) + .5) / vec2(imageSize(oImg));
	float cs = uv.x * 2. - 1., r = uRg + clamp(uv.y, .0005, .9995) * (uRt - uRg);
	vec3 sd = vec3(sqrt(max(0., 1. - cs * cs)), cs, 0.), ro = vec3(0., r, 0.), L2 = vec3(0.), f = vec3(0.);
	const int SQ = 8, N = 20;
	for (int i = 0; i < SQ; i++) for (int j = 0; j < SQ; j++) {
		float th = PI * (float(i) + .5) / float(SQ), ph = acos(1. - 2. * (float(j) + .5) / float(SQ));
		vec3 rd = vec3(cos(2. * th) * sin(ph), cos(ph), sin(2. * th) * sin(ph));
		float tg = raySph(ro, rd, uRg), dt = (tg > 0. ? tg : raySph(ro, rd, uRt)) / float(N);
		vec3 T = vec3(1.), l = vec3(0.), lf = vec3(0.);
		for (int k = 0; k < N; k++) {
			vec3 p = ro + rd * (float(k) + .3) * dt, sr, sm, ex;
			float pr = length(p);
			medium(max(0., pr - uRg), sr, sm, ex);
			vec3 st = exp(-ex * dt), sc = sr + sm, one = T * (sc - sc * st) / max(ex, vec3(1e-12));
			lf += one;
			l += one * sunT(pr, dot(p, sd) / pr) / (4. * PI);
			T *= st;
		}
		if (tg > 0.) {
			float mu = dot(normalize(ro + rd * tg), sd);
			l += T * sunT(uRg, mu) * max(0., mu) * uGroundW.rgb / PI;
		}
		L2 += l;
		f += lf;
	}
	L2 /= float(SQ * SQ);
	f /= float(SQ * SQ);
	imageStore(oImg, ivec2(gl_GlobalInvocationID.xy), vec4(L2 / (1. - min(f, vec3(.985))), 1.));
}
