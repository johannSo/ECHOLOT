shader_type spatial;
render_mode fog_disabled, specular_occlusion_disabled, shadows_disabled;
// Broken blocks at the feet of the chimneys (bloecke in src/entities/dive/floor.ts)
#define LAKE_GLOW
#define LAKE_SSS vec3(.004, .012, .014)
#define LAKE_SHADOW
#include "lake.gdshaderinc"

vec3 lakeGlow(StdSurface s, vec3 wL) { return vec3(.1, .55, .6) * wShell(vRel) * .06; }
#include "water_body.gdshaderinc"
