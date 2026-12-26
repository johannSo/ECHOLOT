shader_type spatial;
render_mode fog_disabled, specular_occlusion_disabled, shadows_disabled, cull_disabled, depth_draw_never;
// Thin plates of ice that hang from the ceiling (plattchen in src/entities/dive/ceiling.ts)
#define LAKE_VERTEX
#define LAKE_GLOW
#define LAKE_SSS vec3(.05, .12, .14)
#define STD_BLEND
#define LAKE_SHADOW
#include "lake.gdshaderinc"
#include "ice_tile.gdshaderinc"

void vertex() {
	vRoute = bendTile(VERTEX, NORMAL);
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
}

vec3 lakeGlow(StdSurface s, vec3 wL) { return vec3(.10, .55, .62) * wShell(vRel) * .5 * s.alpha; }
#include "water_body.gdshaderinc"
