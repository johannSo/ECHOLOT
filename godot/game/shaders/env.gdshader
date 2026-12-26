shader_type sky;
// Surroundings as light: the small model of src/render/env.ts with sky, disc of the planet and light from its ground.
// Only Godot's radiance map is made of it (Render/EnvSky.cs); it is never seen as a background.
uniform vec3 uSky;
uniform vec3 uGround;
uniform vec3 uUpDir = vec3(0., 1., 0.);
uniform vec3 uSunTo = vec3(0., 1., 0.);
uniform vec3 uSunLight;
uniform vec3 uPlanetDir = vec3(0., -1., 0.);
uniform float uPlanetCos;   // cosine of the angular radius of the planet; 2 = no planet
uniform float uEnergy = 1.;   // of the background while the map is made: Godot multiplies the map by it, and again whenever the map is used

void sky() {
	vec3 d = normalize(EYEDIR);
	float g = smoothstep(uPlanetCos - .03, uPlanetCos + .03, dot(d, uPlanetDir));
	vec3 above = uSky / 3.1416 * (1. + .6 * pow(max(0., 1. - abs(dot(d, uUpDir))), 3.) + .8 * pow(max(0., dot(d, uSunTo)), 6.));
	vec3 below = uGround / 3.1416 / max(.02, 1. - uPlanetCos * uPlanetCos);
	COLOR = max(mix(above, below, g), uSunLight * 2e-5) / uEnergy;
}
