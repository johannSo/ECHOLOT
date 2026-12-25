shader_type sky;
// Stand-in for Render/EnvSky while the picture chain is being built: the light around the ship as in src/render/env.ts.
// Parameters and not the global uniforms: Godot only draws the sky afresh when its material changes.
uniform vec3 uSky;
uniform vec3 uGround;
uniform vec3 uOverhead;
uniform vec3 uToSun;
uniform vec3 uSunlight;
uniform float uPlanetCos = 0.;

void sky() {
	vec3 d = EYEDIR;
	float below = smoothstep(uPlanetCos - .03, uPlanetCos + .03, dot(d, -uOverhead));
	vec3 above = uSky / PI * (1. + .6 * pow(max(0., 1. - abs(dot(d, uOverhead))), 3.) + .8 * pow(max(0., dot(d, uToSun)), 6.));
	vec3 ground = uGround / PI / max(.02, 1. - uPlanetCos * uPlanetCos);
	COLOR = max(mix(above, ground, below), uSunlight * 2e-5);
}
