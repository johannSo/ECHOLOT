// Second half of flesh.gdshaderinc, for the end of a shader that has a crPaint().
void fragment() {
	CrSurface s = crSurface(normalize(NORMAL), VIEW);
	crPaint(s, VIEW);
#ifdef CR_SOLID
	s.cover = 1.;
#endif
	float far = length(VERTEX);
	vec3 keep = exp(-uCrExtinction * far), added = uCrInscatter * (1. - keep) * s.cover;
#ifdef CR_CLOUDS
	vec4 haze = cloudHaze(SCREEN_UV, far, s.cover);
	keep *= haze.a;
	added = added * haze.a + haze.rgb;
#endif
#ifdef CR_WATER
	keep *= exp(-W_EXT * far);
#endif
	ROUGHNESS = stdRoughness(s.roughness, s.smoothed);
	NORMAL = s.normal;
	METALLIC = 0.;
	vCrColour = vec4(s.colour * s.cover * keep, s.thin);
	vCrThrough = vec4(s.through, s.volume);
	vCrInner = vec4(s.inner * s.cover * keep, s.wrap);
	vCrInnerN = vec4(s.innerN, s.forward);
	vCrSpec = s.spec * keep;
	// Godot adds the light from the surroundings: ambient * ALBEDO + radiance * SPECULAR² * .16
	ALBEDO = vCrColour.rgb * (1. - stdMirrored(vec3(CR_F0), stdDFG(ROUGHNESS, clamp(dot(s.normal, VIEW), 0., 1.)))) * uCrAmbient;
	SPECULAR = sqrt(CR_F0 / .16 * s.ambSpec * s.spec * keep.g * uCrAmbient);
	vec3 lit = s.emissive * keep + added, L;
#ifdef CR_GLOW
	lit += crGlow(s, VIEW) * keep;
#endif
	mat3 toScene = mat3(INV_VIEW_MATRIX);
#ifdef CR_WATER
	for (int i = 0; i < W_LIGHTS; i++) {
		vec3 lamp = wLight(i, toScene * VERTEX, L);
#else
	for (int i = 0; i < 2; i++) {
		vec3 lamp = stdLamp(i, toScene * VERTEX, L);
#endif
		if (lamp.x + lamp.y + lamp.z > 0.) lit += crLight(NORMAL, VIEW, L * toScene, ROUGHNESS, lamp, vCrColour, vCrThrough, vCrInner, vCrInnerN, vCrSpec);
	}
	EMISSION = lit;
#ifndef CR_SOLID
	ALPHA = s.cover;
#endif
}

void light() {
	if (LIGHT_IS_DIRECTIONAL) SPECULAR_LIGHT += crLight(NORMAL, VIEW, LIGHT, ROUGHNESS, LIGHT_COLOR * ATTENUATION, vCrColour, vCrThrough, vCrInner, vCrInnerN, vCrSpec);
}
