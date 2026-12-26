shader_type spatial;
render_mode fog_disabled, specular_occlusion_disabled, shadows_disabled;
// The probe Nereus (src/entities/dive/nereus.ts)
#define LAKE_GLOW
#define LAKE_SHADOW
#include "lake.gdshaderinc"

vec3 lakeGlow(StdSurface s, vec3 wL) { return vec3(.12, .6, .65) * wShell(vRel) * .05; }
#include "water_body.gdshaderinc"
