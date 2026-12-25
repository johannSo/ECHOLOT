// Shape of the heartbeat for a phase in beats: pulseGLSL in src/entities/creatures/rhythm.ts. core/Game/Rhythm.cs has the same
// numbers, tests/CreatureTests.cs compares them. The including file sets CR_VOICES = how many worlds sing.
// at, gain so that the peak is 1 · gain, 1/attack, 1/release
float crVoice(float s, vec4 v) {
	float x = s - v.x;
	x += x < 0. ? 2.4 : 0.;
	return v.y * (1. - exp(-x * v.z)) * exp(-x * v.w);
}
float crPulse(float phase) {
	float s = fract(phase) * 2.4;
	float r = crVoice(s, vec4(0.00000, 1.86919, 20.00000, 5.00000)) + crVoice(s, vec4(0.40000, 1.37758, 22.22222, 5.88235));
#if CR_VOICES > 1
	r += crVoice(s, vec4(1.60000, 0.76100, 11.11111, 4.16667));
#endif
#if CR_VOICES > 2
	r += crVoice(s, vec4(2.00000, 0.83298, 3.33333, 2.38095));
#endif
#if CR_VOICES > 3
	r += crVoice(s, vec4(1.00000, 0.51962, 33.33333, 16.66667)) + crVoice(s, vec4(1.14000, 0.35812, 33.33333, 12.50000));
#endif
#if CR_VOICES > 4
	r += crVoice(s, vec4(0.20000, 0.67631, 1.42857, 1.11111));
#endif
	return min(r, 1.);
}
