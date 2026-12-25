#[compute]
#version 450
// First half of METER of src/render/pipeline.ts: the same 20 x 14 samples for the mean and 64 x 36 for the highlights, but
// spread over many invocations. One pixel doing all of it took 1 ms on a GTX 1080.
#include "common.glslinc"
#include "meter.glslinc"
layout(local_size_x = 8, local_size_y = 4) in;
layout(set = 0, binding = 1, std430) buffer Meter { MeterData m; };
layout(set = 0, binding = 2) uniform sampler2D uSmall;   // third step of the bloom
void main() {
	ivec2 p = ivec2(gl_GlobalInvocationID.xy);
	float ref = uMeter.x;
	if (p.x < 20 && p.y < 14) {
		// Weighted towards the middle; dark pixels hardly count, like spot metering of the lit subject
		vec2 q = (vec2(p) + .5) / vec2(20., 14.), d = (q - .5) * vec2(1.5, 1.7);
		float l = dot(textureLod(uSmall, q, 0.).rgb, vec3(.2126, .7152, .0722));
		float k = exp(-dot(d, d) * 1.8) * smoothstep(ref * .0004, ref * .03, l) + .002;
		atomicAdd(m.sumLog, int(round(log(clamp(l / ref, 1e-5, 2.)) * k * METER_ONE)));
		atomicAdd(m.sumWeight, int(round(k * METER_ONE)));
	}
	// Histogram without the disc of the sun, its glare and reflections
	vec2 q = (vec2(p) + .5) / vec2(64., 36.), ds = (q - uSunS.xy) * vec2(1.78, 1.);
	if (uSunS.z > 0. && dot(ds, ds) < .007) return;
	vec3 c = textureLod(uSmall, q, 0.).rgb;
	float l = mix(dot(c, vec3(.2126, .7152, .0722)), max(c.r, max(c.g, c.b)), .3) / ref;
	if (l < 1.6) atomicAdd(m.histogram[int(clamp((log2(max(l, 1e-6)) + 8.) * 3.6, 0., 31.))], 1u);
}
