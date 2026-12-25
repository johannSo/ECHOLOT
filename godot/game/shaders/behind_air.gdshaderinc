// Transparent things are drawn after haze and clouds. What stands behind them (rings, aurora, airglow) takes from these
// pictures what the browser version got by drawing them first. Render/AirVeil.cs keeps the pictures up to date.
uniform sampler2D uAirT : hint_default_white, filter_linear, repeat_disable;     // share of light the air lets through
uniform sampler2D uAirL : hint_default_black, filter_linear, repeat_disable;     // light the air adds
uniform sampler2D uCloudL : hint_default_black, filter_linear, repeat_disable;   // light of the clouds, a = share they let through

// For things that only add light.
vec3 behindAir(vec3 light, vec2 screen) {
	return light * textureLod(uAirT, screen, 0.).rgb * textureLod(uCloudL, screen, 0.).a;
}
// For things that cover what is behind them, with premultiplied light: the background already has haze and clouds, so the
// covered share of both has to come back.
vec3 coverBehindAir(vec3 light, float cover, vec2 screen) {
	vec4 cloud = textureLod(uCloudL, screen, 0.);
	return (light * textureLod(uAirT, screen, 0.).rgb + cover * textureLod(uAirL, screen, 0.).rgb) * cloud.a + cover * cloud.rgb;
}
