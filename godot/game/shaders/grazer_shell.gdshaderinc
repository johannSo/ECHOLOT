// Skin of the grazers: gelatine over rings and bands of muscle
#define CR_F0 .007
#define CR_ROUGHNESS .42
#include "grazer.gdshaderinc"

varying vec3 vON;
varying vec3 vVX;
varying vec3 vVY;
varying vec3 vVZ;

void vertex() {
	vON = NORMAL;
	vec3 rest;
	vec4 limb;
	crStand(VERTEX, NORMAL, CUSTOM0, INSTANCE_CUSTOM, false, rest, limb);
	vP = rest;
	vRig = limb;
	vSeed = INSTANCE_CUSTOM.y;
	mat3 m = mat3(MODELVIEW_MATRIX);
	float size = length(m[0]);
	vVX = m[0] / size;
	vVY = m[1] / size;
	vVZ = m[2] / size;
}

vec3 grazerPicture(sampler2D picture, vec3 q, vec3 w) { return texture(picture, q.zy).rgb * w.x + texture(picture, q.zx).rgb * w.y + texture(picture, q.xy).rgb * w.z; }

void crPaint(inout CrSurface s, vec3 view) {
	vec3 bw = pow(abs(normalize(vON)), vec3(3.));
	bw /= bw.x + bw.y + bw.z;
	vec3 q = vP * 2.1 + vSeed * 7., d = grazerPicture(tDetail, q, bw), e = grazerPicture(tDetail, q * 3., bw), n = grazerPicture(tNormal, q * 1.6, bw);
	float w = vRig.y, limb = smoothstep(.02, .26, w), wave = vP.z * 88. + .8 * sin(vP.x * 22.) + n.b * 2.;
	float ring = pow(.5 + .5 * sin(wave), 16.) * (1. - limb);                                          // rings of muscle
	float annu = .5 + .5 * sin(vP.y * 420. + n.b * 2.);
	annu *= annu * limb * step(vRig.z, 1.5);                                                           // rings of the feet
	s.normal = normalize(s.normal + (vVX * (n.x - .5) + vVY * (n.y - .5)) * .7 + vVZ * (.10 * cos(wave) * (1. - limb)) + vVY * (.11 * cos(vP.y * 420.) * limb));
	s.nv = clamp(abs(dot(s.normal, view)), .05, 1.);
	float az = atan(vP.x, -(vP.y + .215)), bands = 0.;
	for (int i = 0; i < 5; i++) {
		float da = (abs(az + 2.5133 - 1.25664 * float(i))) / .10;
		bands += exp(-da * da);
	}
	bands *= (1. - limb) * (.7 + .5 * d.b);
	float path = 1. / (.14 + s.nv);
	float tau = (.36 + .16 * n.b) * pow(path, 1.15) * (1. - .45 * limb) + .05 * path * (1. - smoothstep(.03, .08, vRig.w)) + ring * .22 + bands * .55
		+ d.b * d.b * .12 + e.b * e.b * .12 + d.r * .035 + annu * .12;
	float gran = smoothstep(.25, .7, d.g) + .6 * smoothstep(.35, .8, e.g), tip = limb * smoothstep(.80, 1., w) * step(vRig.z, 1.5);
	tau += gran * .35 + tip * .35;
	vec3 c = mix(vec3(.34, .44, .52), vec3(.80, .86, .90), clamp(bands * .6 + ring * .8 + d.b * .25, 0., 1.));
	c = mix(c, vec3(.66, .30, .29), .10 + .24 * n.b + .10 * limb * (1. - w) + .15 * limb * step(2.5, vRig.z));
	c = mix(c, vec3(.80, .74, .66), clamp(gran + tip * .45 + annu * .25, 0., 1.));
	// The content of the gut tints the gelatine around it
	vec2 off = vP.xy - vec2(0., -.235);
	s.colour = mix(c, vec3(.50, .30, .13), exp(-dot(off, off) / .02) * (1. - limb) * s.nv * .55);
	s.cover = 1. - exp(-tau);
	s.thin = .6;
	s.volume = .42;
	s.forward = .4;
	s.through = vec3(1., .84, .74);
	s.roughness = .40;
}

vec3 crGlow(CrSurface s, vec3 view) {
	return s.colour * vec3(.06, .42, .52) * (pow(1. - abs(dot(s.normal, view)), 2.5) * (.05 + .22 * crPulse(wBeat())));
}
