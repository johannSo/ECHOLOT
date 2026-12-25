shader_type spatial;
render_mode unshaded, blend_add, cull_front, depth_test_disabled, depth_draw_never, fog_disabled, shadows_disabled;
// Exhaust of all engines: a cone is marched through inside a box per nozzle. EX_V and EX_F in src/entities/ship/fx.ts.
// Every box is an instance: its transform leads from nozzle axes (z = where the gas goes, length 1) to the scene,
// INSTANCE_CUSTOM = radius, thrust, kind (0 main, 1 lift, 2 attitude jet), random number.
global uniform vec3 uScene;   // where the camera stands in the scene, see globals.gdshaderinc
uniform sampler2D uDepth : hint_depth_texture, filter_nearest, repeat_disable;
uniform float uNear = .05;
uniform float uAir = 0.;       // 0 vacuum, 1 dense air
uniform float uBright = 1.;    // luminance
uniform int uSteps = 13;
global uniform float uTime;

varying flat vec3 vFrom;       // camera in nozzle axes
varying flat vec3 vAxisX;
varying flat vec3 vAxisY;
varying flat vec3 vAxisZ;
varying flat vec4 vJet;
varying flat vec3 vCone;       // radius at the mouth, growth per m, length
varying vec3 vRel;

void vertex() {
	vJet = INSTANCE_CUSTOM;
	float r = vJet.x, t = vJet.y, jet = step(1.5, vJet.z);
	float len = mix(mix(26., 15., uAir) * (.5 + .5 * t) * r / .76, mix(4.5, 1.6, uAir), jet);
	float grow = mix(mix(.40, .035, uAir), mix(.30, .07, uAir), jet);
	vCone = vec3(r * mix(.62, .60, uAir), grow, len);
	float wide = 2.5 * (vCone.x + grow * len) + .02;
	vAxisX = MODEL_MATRIX[0].xyz;
	vAxisY = MODEL_MATRIX[1].xyz;
	vAxisZ = MODEL_MATRIX[2].xyz;
	vec3 mouth = MODEL_MATRIX[3].xyz - uScene;
	vFrom = -vec3(dot(mouth, vAxisX), dot(mouth, vAxisY), dot(mouth, vAxisZ));
	VERTEX = vec3(VERTEX.xy * 2. * wide, (VERTEX.z + .5) * len);
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
}

float ign(vec2 p) { return fract(52.9829189 * fract(dot(p, vec2(.06711056, .00583715)))); }

void fragment() {
	vec3 ray = normalize(vRel);
	float depth = texture(uDepth, SCREEN_UV).r;
	float far = depth <= 0. ? 1e13 : uNear / depth / max(.05, dot(ray, -INV_VIEW_MATRIX[2].xyz));
	vec3 rd = vec3(dot(ray, vAxisX), dot(ray, vAxisY), dot(ray, vAxisZ)), ro = vFrom;
	float w0 = vCone.x, g = vCone.y, L = vCone.z, r0 = vJet.x, jet = step(1.5, vJet.z);
	// Slab 0..L and the wall of the cone
	float iz = 1. / (abs(rd.z) < 1e-4 ? 1e-4 : rd.z), za = -ro.z * iz, zb = (L - ro.z) * iz;
	float t0 = max(0., min(za, zb)), t1 = min(far, max(za, zb));
	float a = 2.4 * w0, b = 2.4 * g, k = a + b * ro.z;
	float A = dot(rd.xy, rd.xy) - b * b * rd.z * rd.z, B = dot(ro.xy, rd.xy) - b * k * rd.z, C = dot(ro.xy, ro.xy) - k * k, D = B * B - A * C;
	if (A > 0.) {
		if (D < 0.) discard;
		D = sqrt(D);
		t0 = max(t0, (-B - D) / A);
		t1 = min(t1, (-B + D) / A);
	} else if (D > 0.) {
		D = sqrt(D);
		float q1 = (-B - D) / A, q2 = (-B + D) / A;
		if (rd.z > 0.) t0 = max(t0, max(q1, q2));
		else t1 = min(t1, min(q1, q2));
	}
	if (t1 <= t0) discard;
	int n = jet > .5 ? 6 : uSteps;
	float way = t1 - t0, bias = smoothstep(.15, .9, abs(rd.z)), j = ign(FRAGCOORD.xy + fract(uTime * 7.) * 61.);
	float cell = r0 * 2.5, thrust = vJet.y, seed = vJet.w * 17.;
	vec3 sum = vec3(0.);
	for (int i = 0; i < n; i++) {
		float u = (float(i) + j) / float(n), v = mix(u, u * u * u, bias), dt = way * mix(1., 3. * u * u, bias) / float(n);
		vec3 p = ro + rd * (rd.z > 0. ? t0 + way * v : t1 - way * v);
		float z = max(p.z, 0.), r = length(p.xy);
		// Vacuum: a transparent fan with a bright core at the mouth and a weak shock at the rim
		float w = w0 + g * z, q = r / w, thin = w0 / w;
		float flicker = 1. + .05 * sin(uTime * 61. + z * 2. + seed) + .04 * sin(uTime * 97. - z * 3.1 + seed * 2.);
		float core = pow(thin, 3.9) * exp(-q * q), rim = (q - 1.18) / .22, shock = exp(-rim * rim) * thin * thin * .05 * exp(-z / (r0 * 7.));
		vec3 inVacuum = jet > .5 ? vec3(.92, .95, 1.) * core * 1.5
			: mix(vec3(.46, .54, 1.), vec3(1., .94, .9), smoothstep(.10, .75, thin * exp(-q * q * .6))) * core + vec3(.42, .55, 1.) * shock;
		// Air: pinched, with shock diamonds and a turbulent rim
		vec3 inAir = vec3(0.);
		if (uAir > .02) {
			float phase = 6.2831853 * z / cell, fade = exp(-z / (cell * 3.4)), wa = w0 * (1. - .24 * fade * (.5 - .5 * cos(phase))) + .035 * z, qa = r / wa;
			float edge = 1. + .35 * sin(uTime * 47. - z * 4.2 / r0 + seed + atan(p.y, p.x) * 3.) * smoothstep(0., L * .5, z) * min(qa, 1.);
			float body = exp(-qa * qa * 1.15 * edge), narrow = r / (w0 * .40);
			float mach = pow(max(0., .5 + .5 * cos(phase + 2.4)), 7.) * exp(-narrow * narrow) * fade;
			inAir = jet > .5 ? vec3(.9, .93, 1.) * body * exp(-z / (L * .3)) * .9
				: (vec3(.36, .42, .95) * .75 + vec3(.85, .62, .72) * .45 * fade) * body * exp(-z / (L * .42)) + vec3(1., .80, .62) * mach * 1.25
					+ vec3(1., .9, .85) * exp(-qa * qa * 2.) * exp(-z / (r0 * .9)) * .9;
		}
		sum += mix(inVacuum, inAir, uAir) * flicker * dt * (1. - smoothstep(L * .55, L, z));
	}
	float gain = jet > .5 ? 6. : mix(1.9, 3., uAir) * (.35 + .65 * thrust) / r0 * .62;
	ALBEDO = sum * gain * thrust * uBright;
}
