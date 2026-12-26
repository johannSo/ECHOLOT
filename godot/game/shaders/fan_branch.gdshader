shader_type spatial;
render_mode skip_vertex_transform, cull_front, fog_disabled;
// Stems, beads and holdfasts of the net fans of Enceladus (fan-branch in src/entities/creatures/enc_fan.ts).
// CUSTOM0: kind (0 stem, 1 bead, 2 holdfast) / 4, way along the fan and two more numbers of the model.
#define CR_F0 .02
#define CR_ROUGHNESS .42
#define CR_SOLID
#include "flesh.gdshaderinc"
#include "sstep.gdshaderinc"
#include "fan.gdshaderinc"

uniform sampler2D tDetail : filter_linear_mipmap_anisotropic, repeat_enable;

varying vec4 vF;
varying vec3 vP;
varying vec3 vView;   // axes of the camera
varying float vPulse;
varying float vSeed;

void vertex() {
	vec4 turn = ringRow(INSTANCE_ID, 0), at = ringRow(INSTANCE_ID, 1), f = ringRow(INSTANCE_ID, 2);
	vec3 wall = ringRow(INSTANCE_ID, 3).xyz, p = VERTEX, n = NORMAL;
	float kind = floor(CUSTOM0.x * 4. + .5), pu = crPulse(uBeat - .03 - f.z - CUSTOM0.y * .16);
	if (kind == 1.) p += n * (.0022 * pu * CUSTOM0.w - .0008);
	if (kind == 0.) p += n * .0009;
	if (kind != 2.) p = crSway(p, f.y);
	else {
		vec3 t = normalize(cross(wall, vec3(0., 0., 1.))), b = cross(t, wall);
		p = t * p.x + wall * (p.y + .012) + b * p.z;
		n = t * n.x + wall * n.y + b * n.z;
	}
	vF = vec4(kind, CUSTOM0.yzw);
	vP = p;
	vPulse = pu;
	vSeed = f.x;
	NORMAL = mat3(VIEW_MATRIX) * normalize(mat3(MODEL_MATRIX) * crTurn(turn, n));
	VERTEX = vView = mat3(VIEW_MATRIX) * ((MODEL_MATRIX * vec4(crTurn(turn, p) * at.w + at.xyz, 1.)).xyz - uScene);
}

void crPaint(inout CrSurface s, vec3 view) {
	vec3 n = texture(tNormal, vP.xy * 3. + vSeed).rgb, d = texture(tDetail, vP.xy * vec2(9., 5.) + vSeed).rgb;
	if (vF.x < .5) {
		vec3 c = mix(crFanCol(vF.y, vSeed, n.b), vec3(.95, .90, .80), .35 * d.b * d.b);
		// Hoar frost on the lower stem, where it touches the ice
		float fr = sstep(.24, .02, vP.y + .16 * (n.b - .5)) * smoothstep(.15, .55, d.g + .7 * n.b + .5 * sstep(.08, 0., vP.y));
		s.colour = mix(c, vec3(.80, .86, .90), fr * .8);
		s.roughness = mix(.40, .75, fr);
		s.normal = normalize(s.normal + vec3(n.xy - .5, 0.) * .8);
		s.thin = .25;
		s.volume = .25;
		s.through = vec3(1., .58, .36);
	} else if (vF.x < 1.5) {
		s.colour = mix(vec3(.80, .66, .50), vec3(.92, .88, .80), vF.w);
		s.thin = .8;
		s.volume = .7;
		s.through = vec3(1., .82, .62);
		s.roughness = .3;
		s.emissive += vec3(.52, .80, .66) * .42 * vPulse * uGlow * (.35 + .65 * vF.w) * (.5 + vF.z);
	} else {
		s.colour = vec3(.30, .38, .42) * (.7 + .5 * n.b);
		s.roughness = .12;
		s.thin = .7;
		s.volume = .6;
		s.through = vec3(.8, .95, 1.);
		s.normal = normalize(s.normal + vec3(n.xy - .5, 0.) * .7);
	}
	s.colour *= mix(.30, 1., smoothstep(1., 9., length(vView)));
}
#include "flesh_body.gdshaderinc"
