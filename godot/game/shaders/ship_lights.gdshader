shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, fog_disabled, shadows_disabled;
// Halos of navigation lights, flash, landing and flood lamps, and the ship as a point far away. points() in shipView.ts.
// Every light is a square with its corner in UV; COLOR = colour, CUSTOM0.xyz = direction, w = kind.
// Kinds: 0 navigation, 1 flash, 2 landing lamp, 3 far point, 4 flood lamp.
global uniform vec3 uScene;   // where the camera stands in the scene, see globals.gdshaderinc
uniform vec4 uLevel;       // of the kinds 0 to 3
uniform float uFlood;      // of kind 4
uniform float uBright;     // luminance
uniform float uPixels;     // height of the picture / (2 tan(fov / 2))
uniform vec3 uSunlight;

varying vec3 vLight;
varying vec2 vCorner;

void vertex() {
	int kind = int(CUSTOM0.w + .5);
	vec3 w = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
	float d = length(w);
	vec3 v = -w / d;
	float c = dot(normalize(mat3(MODEL_MATRIX) * CUSTOM0.xyz), v);
	float level = kind == 4 ? uFlood : uLevel[kind];
	level *= kind == 2 || kind == 4 ? smoothstep(.1, .95, c) : kind == 0 ? smoothstep(-.55, .1, c) : 1.;
	float size = kind == 2 ? .42 : kind == 4 ? .26 : kind == 1 ? .75 : .34;
	float px = size * uPixels / d, shown = max(px, kind == 3 ? 2.2 : 3.4);
	vLight = (kind == 3 ? uSunlight * .8 : COLOR.rgb * uBright) * level * (kind == 3 ? 1. : min(1., pow(px / shown, 1.1)));
	vCorner = UV * 2. - 1.;
	w += v * min(d * .5, kind == 3 ? 0. : .22);
	POSITION = level <= .001 ? vec4(2., 2., 2., 1.) : PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * w, 1.);
	// Corners in pixels: a square that faces the camera
	if (level > .001) POSITION.xy += vCorner * shown * 2. / VIEWPORT_SIZE * POSITION.w;
}

void fragment() {
	float r = length(vCorner);
	if (r > 1.) discard;
	ALBEDO = vLight * (exp(-r * r * 18.) * 2. + .16 * pow(1. - r, 3.) / (.12 + r));
}
