// What both shaders of the spray in the crevice share (vapour() in src/entities/sites/damascus.ts).
#include "globals.gdshaderinc"
#include "noise.gdshaderinc"
#include "sstep.gdshaderinc"
uniform float uBase;   // height of the edge
uniform float uLum;    // light that seeps in
uniform float uPu;     // glow of the colony
uniform vec3 uCol0;    // its middle
