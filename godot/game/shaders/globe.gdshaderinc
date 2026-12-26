// GLOBE_VERT and GLOBE_FRAG of src/render/globe.ts: a cap of rings from the point below the camera to exactly the horizon.
// So the outline is smooth at every distance, and the position is good to a metre (computed relative to the camera).
// The mesh (Render/Globe.cs) holds ring 0…1, cosine and sine. Everything here is in the axes of the body.
#include "turned.gdshaderinc"
uniform vec3 uNad;    // from the centre to the camera
uniform vec3 uTan;
uniform vec3 uBit;
uniform float uH;     // height of the camera above the globe
uniform float uRad;
uniform float uThM;   // angle to the horizon
uniform float uFl;    // 1 - flattening
uniform vec4 uTurn;   // body axes to scene axes, a quaternion
uniform vec3 uSunB;
uniform vec3 uE;      // sunlight at the body
varying vec3 vD;      // direction from the centre
varying vec3 vPb;     // position relative to the camera

const float GLOBE_PI = 3.14159265;

// Position in scene axes. dir and rel belong into vD and vPb; only vertex() may write varyings.
vec3 globeVertex(vec3 ring, out vec3 dir, out vec3 rel) {
	float th = uThM * ring.x, s = sin(th * .5), sn = sin(th);
	vec3 t = uTan * ring.y + uBit * ring.z, p = uNad * (-uH - 2. * uRad * s * s) + t * (uRad * sn);
	dir = uNad * cos(th) + t * sn;
	p.y *= uFl;
	rel = p;
	return turned(uTurn, p);
}
// Map coordinates; row 0 is the north pole
vec2 eqUv(vec3 d) { return vec2(atan(-d.z, d.x) / 6.2831853 + .5, clamp(.5 - asin(clamp(d.y, -1., 1.)) / GLOBE_PI, .0002, .9998)); }
// Derivative without the jump at the seam of the map
vec2 eqD(vec2 d) { return vec2(d.x - floor(d.x + .5), d.y); }
// Smooth edge: distance to the outline in pixels is about (N.V)^2 / 2. compose.glsl knows this formula.
float rimOf(float q, float width) { return clamp(q / max(width, 1e-7) + .1, 0., 1.); }
