// SKYMAP_GLSL of src/entities/sites/common.ts: the true sky in a small map, for reflections in liquids. It is computed by
// core/World/Sites/SkyMap; Entities/Sites/SkyPicture sets the uniforms.
uniform sampler2D uSkyM : filter_linear, repeat_enable;   // across azimuth, down root of the height above the horizon
uniform vec3 uSkX;   // axes of the place in scene axes: east, up, south
uniform vec3 uSkY;
uniform vec3 uSkZ;

vec3 skyMap(vec3 d) {
	float e = asin(clamp(dot(d, uSkY), 0., 1.)), rows = float(textureSize(uSkyM, 0).y);
	// It repeats across only
	return textureLod(uSkyM, vec2(atan(dot(d, uSkX), -dot(d, uSkZ)) / 6.283185 + .5, clamp(sqrt(e / 1.570796), .5 / rows, 1. - .5 / rows)), 0.).rgb;
}
