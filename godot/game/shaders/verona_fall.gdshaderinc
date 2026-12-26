// FALL in dust() of src/entities/sites/verona.ts: dust of ice that trickles from the edge of Verona Rupes in free fall.
#include "globals.gdshaderinc"
#include "noise.gdshaderinc"
#include "sstep.gdshaderinc"

float gust(float i, float t) { return smoothstep(.15, .75, .5 + .5 * sin(t * .11 + i * 2.3) * cos(t * .043 + i * 1.1) + .12); }

vec3 fall(vec3 p, vec2 v, float t) { return vec3(p.x + v.x * t, p.y + .45 * t * (.3 + .7 * fract(v.x * 37.)) - .5 * .079 * t * t, p.z + v.y * t); }
