#[compute]
#version 450
// Second half of METER of src/render/pipeline.ts: exposure from the sums and the histogram, adapted slowly. Clears the counters.
#include "common.glslinc"
#include "meter.glslinc"
layout(local_size_x = 1) in;
layout(set = 0, binding = 1, std430) buffer Meter { MeterData m; };
void main() {
	float ref = uMeter.x, rate = uMeter.y, lowest = uMeter.z, highest = uMeter.w, keep = uMeter2.y, gain = uMeter2.z;
	float L = ref * exp(float(m.sumLog) / float(max(m.sumWeight, 1)));
	float e0 = clamp(.16 / max(L, 1e-9), lowest, highest);
	// The brightest quarter of a percent stays below about 80 % of the output, otherwise sunlit planets behind a dark cabin
	// burn out. keep: this share of the unprotected exposure remains at least (near the ground).
	float hi = 0., wide = 0., a = 0.;
	for (int i = 31; i >= 0; i--) {
		float h = float(m.histogram[i]) / 2304., b = a + h;
		if (a < .0025 && b >= .0025) hi = ref * exp2((float(i) + 1. - (.0025 - a) / h) / 3.6 - 8.);
		if (b >= .04) { wide = ref * exp2((float(i) + 1. - (.04 - a) / h) / 3.6 - 8.); break; }
		a = b;
	}
	float gd = min(1., keep / .6);
	hi = max(hi, wide * 1.9 * (1. - gd));   // large even areas (Uranus) look white at 80 % already
	float e = clamp(min(e0, max(mix(1.1, 1.8, gd) / max(hi * gain, 1e-9), e0 * keep)), lowest, highest);
	float p = m.exposure, r = e < p ? min(1., rate * (e < e0 * .97 ? 4. : 2.2)) : rate;
	m.exposure = uMeter2.w > 0. ? uMeter2.w : uMeter2.x > .5 || m.ready < .5 || !(p > 0.) ? e : exp(mix(log(p), log(e), r));
	m.unprotected = e0;
	m.highlight = hi;
	m.ready = 1.;
	for (int i = 0; i < 32; i++) m.histogram[i] = 0u;
	m.sumLog = 0;
	m.sumWeight = 0;
}
