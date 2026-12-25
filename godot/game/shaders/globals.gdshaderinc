// The uniforms of src/render/shared.ts under the same names. Every lit shader includes this file.
// All positions and directions are in scene axes = axes of the reference body, with the camera at (0, 0, 0).
// Only the engine's own space is moved a little: place = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene, and for the
// view mat3(VIEW_MATRIX) * place. In shadow passes VIEW_MATRIX * vec4(place + uScene, 1.).
global uniform vec3 uScene;      // where the camera stands in the scene (RenderHost.Shift)
global uniform float uTime;
global uniform vec3 uSunDir;
global uniform vec3 uSunColor;   // sunlight at the camera, through the air
global uniform vec3 uSunRaw;     // the same without air
global uniform vec3 uAmbSky;
global uniform vec3 uAmbGround;
global uniform vec4 uShine;      // direction of the parent body, its share of uAmbSky
global uniform vec3 uUp;
global uniform vec4 uPlanet;     // centre of the reference body, radius
global uniform float uRefLum;    // PipelineState.RefLum: things that glow scale with it
global uniform vec3 uLampPos0;
global uniform vec3 uLampPos1;
global uniform vec3 uLampDir0;
global uniform vec3 uLampDir1;
global uniform vec3 uLampCol0;
global uniform vec3 uLampCol1;
global uniform vec2 uLampCos0;
global uniform vec2 uLampCos1;

const float ECHO_PI = 3.14159265359;

// Irradiance of lamp i at p (perpendicular to the ray); L = direction to the lamp. LAMP_GLSL of the browser version.
vec3 lampIrradiance(int i, vec3 p, out vec3 L) {
	vec3 d = (i == 0 ? uLampPos0 : uLampPos1) - p;
	float r2 = dot(d, d) + 0.05;
	L = d / sqrt(r2);
	vec2 cone = i == 0 ? uLampCos0 : uLampCos1;
	float s = smoothstep(cone.y, cone.x, dot(-L, i == 0 ? uLampDir0 : uLampDir1));
	return (i == 0 ? uLampCol0 : uLampCol1) * (s * s / r2);
}
