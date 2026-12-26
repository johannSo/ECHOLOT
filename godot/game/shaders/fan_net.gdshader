shader_type spatial;
render_mode skip_vertex_transform, blend_premul_alpha, depth_draw_never, cull_disabled, fog_disabled;
// The net of the fans of Enceladus (fan-net in src/entities/creatures/enc_fan.ts): threads with a thin film of slime between them.
#define CR_F0 .02
#define CR_ROUGHNESS .42
#define CR_DOUBLE
#include "flesh.gdshaderinc"
#include "fan.gdshaderinc"

uniform sampler2D tNet : filter_linear_mipmap_anisotropic, repeat_disable;   // cover, height, way from the stem

varying vec2 vU;
varying vec3 vP;
varying vec3 vView;
varying float vSeed;
varying float vB;

void vertex() {
	vec4 turn = ringRow(INSTANCE_ID, 0), at = ringRow(INSTANCE_ID, 1), f = ringRow(INSTANCE_ID, 2);
	vec3 p = crSway(VERTEX, f.y);
	vU = UV;
	vP = p;
	vSeed = f.x;
	vB = uBeat - .03 - f.z;
	// The engine turns normals of back faces around, and takes the front faces of three.js (anticlockwise) for back faces.
	NORMAL = mat3(VIEW_MATRIX) * -normalize(mat3(MODEL_MATRIX) * crTurn(turn, NORMAL));
	VERTEX = vView = mat3(VIEW_MATRIX) * ((MODEL_MATRIX * vec4(crTurn(turn, p) * at.w + at.xyz, 1.)).xyz - uScene);
}

void crPaint(inout CrSurface s, vec3 view) {
	vec3 t = texture(tNet, vU).rgb, n = texture(tNormal, vP.xy * 2.5 + vSeed).rgb;
	vec2 e = vec2(1. / 2048., 1. / 1024.);
	float mip = clamp(length(fwidth(vU) * vec2(2048., 1024.)) * .5, 0., 1.);
	float hx = texture(tNet, vU + vec2(e.x, 0.)).g - texture(tNet, vU - vec2(e.x, 0.)).g, hy = texture(tNet, vU + vec2(0., e.y)).g - texture(tNet, vU - vec2(0., e.y)).g;
	vec3 px = dFdx(vView), py = dFdy(vView);
	vec2 ux = dFdx(vU), uy = dFdy(vU);
	float det = sign(ux.x * uy.y - ux.y * uy.x);
	vec3 T = normalize((px * uy.y - py * ux.y) * det + 1e-9), B = normalize((py * ux.x - px * uy.x) * det + 1e-9);
	s.normal = normalize(s.normal - (T * hx + B * hy) * 1.5 * (1. - mip));
	s.nv = max(abs(dot(s.normal, view)), .05);
	// A thin film between the meshes, broken here and there. Outline at a fixed level: seen edge-on, the automatic level
	// averages the whole sheet and would show it as a pale pane.
	float in4 = textureLod(tNet, vU, 4.).r, film = .05 * smoothstep(.35, .65, n.b) * smoothstep(.18, .42, in4), rim = smoothstep(.03, .12, max(in4, textureLod(tNet, vU, 2.).r));
	s.cover = clamp(t.r * .96 + film, 0., 1.) * rim;
	if (s.cover < .004) discard;
	s.colour = crFanCol(t.b, vSeed, n.b) * mix(.30, 1., smoothstep(1., 9., length(vView)));
	s.thin = .55;
	s.volume = .4;
	s.through = vec3(1., .70, .42);
	s.forward = .35;
	s.emissive += vec3(.52, .80, .66) * .16 * crPulse(vB - t.b * .16) * uGlow * smoothstep(.62, 1., t.b) * t.r;
}
#include "flesh_body.gdshaderinc"
