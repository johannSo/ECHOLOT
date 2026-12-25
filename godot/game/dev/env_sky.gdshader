shader_type sky;
// Stand-in for Render/EnvSky while the picture chain is being built: the light around the ship as in src/render/env.ts.
#include "../shaders/globals.gdshaderinc"
uniform float uPlanetCos = 0.;

void sky() {
	vec3 d = EYEDIR;
	float below = smoothstep(uPlanetCos - .03, uPlanetCos + .03, dot(d, -uUp));
	vec3 above = uAmbSky / ECHO_PI * (1. + .6 * pow(max(0., 1. - abs(dot(d, uUp))), 3.) + .8 * pow(max(0., dot(d, uSunDir)), 6.));
	vec3 ground = uAmbGround / ECHO_PI / max(.02, 1. - uPlanetCos * uPlanetCos);
	COLOR = max(mix(above, ground, below), uSunColor * 2e-5);
}
