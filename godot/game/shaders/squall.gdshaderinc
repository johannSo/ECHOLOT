// The gust front on Titan for materials: vec4 squall(ro, rd, tS). Include globals, noise and sstep first. The uniforms are
// global, so a material needs nothing else; Render/Post/SquallStage.cs sets them. uSqA.z = 0 while there is no storm.
global uniform vec3 uSqW;   // direction of the wind, horizontal
global uniform vec3 uSqX;   // across it
global uniform vec4 uSqA;   // front ahead of the camera in m (negative = in the storm), height of the camera above the methane, strength, depth of the band
global uniform vec3 uSqC;   // mean luminance in the haze
global uniform vec4 uSqT;   // seconds in the storm, place of the camera across, strength and way of the spray
global uniform vec2 uSqS;   // direction to the sun along uSqW and uSqX
#include "squall_shape.gdshaderinc"
