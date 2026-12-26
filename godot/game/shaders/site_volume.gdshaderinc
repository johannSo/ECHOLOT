// VOL_GLSL of src/entities/sites/common.ts: light from the sky and the sunlit ground inside of caves and halls, from a
// baked volume (core/World/Sites/OccVolume, game/Render/GroundMaterials.SetVolume). Also for materials other than the ground.
uniform sampler3D uOs : filter_linear, repeat_disable;   // sky: share, direction
uniform sampler3D uOg : filter_linear, repeat_disable;   // ground: the same
uniform mat4 uOv;    // axes of the place -> axes of the volume
uniform mat3 uOn;    // scene axes -> axes of the volume
uniform vec3 uO0;    // corner and size of the volume
uniform vec3 uO1;

// Surrounding light at p (axes of the place) with the normal n (scene): sky and ground as far as they are seen from here.
// open = the light without the volume, sky = share of the sky 0…1.
vec3 volAmb(vec3 p, vec3 n, vec3 open, out float sky) {
	vec3 m = uOn * n, q = ((uOv * vec4(p, 1.)).xyz + m * .6 - uO0) / uO1, e = abs(q - .5) * 2.;
	float w = 1. - smoothstep(.88, 1., max(e.x, max(e.y, e.z)));
	sky = 1.;
	if (w <= 0.) return open;
	vec4 a = textureLod(uOs, q, 0.), b = textureLod(uOg, q, 0.);
	float s = max(a.x + dot(a.yzw * 2. - 1., m), 0.), g = max(b.x + dot(b.yzw * 2. - 1., m), 0.);
	float dk = mix(.22, 1., smoothstep(.02, .32, a.x));
	s = max(s - .02, 0.) * dk;
	g = max(g - .02, 0.) * dk;
	sky = mix(1., min(1., a.x * 2.) * dk, w);
	return mix(open, uAmbSky * s + uAmbGround * .8 * g + (uAmbSky * a.x + uAmbGround * b.x) * .10 * dk, w);
}
