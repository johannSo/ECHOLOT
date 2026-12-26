// VERT and FRAG of src/render/terrain.ts. The fields of the look are described at SurfaceLook there.
#include "surf.gdshaderinc"
#include "noise.gdshaderinc"
#include "world_map.gdshaderinc"
#ifndef PATCH
#include "tile.gdshaderinc"
#endif
// The browser version replaces lines of its shader for places; here they are variants, chosen by GroundKind:
//   PATCH       a piece of ground of a place. Normal, cavity and brightness come from its points instead of a tile.
//   VOLUME      PATCH inside of a cave: light from the sky comes from a baked volume.
//   CLIFF       PATCH as a wall (cliffMaterial in src/entities/sites/icekit.ts): level and dusty places look like the ground
//               around, steep ones like broken, dirty ice with cracks and layers.
//   CLIFF_EDGE  CLIFF without bare ice, only the cover: it dissolves into patches where little of it is left.
#ifdef VOLUME
#include "site_volume.gdshaderinc"
#endif
#ifdef CLIFF
#include "cliff.gdshaderinc"
#endif

uniform sampler2DArray uNrm : filter_linear, repeat_disable;   // per layer 65 x 65: normal along T and B, cavity, brightness
uniform sampler2DArray uDetA : source_color, filter_linear_mipmap_anisotropic, repeat_enable;   // grain: colour, height
uniform sampler2DArray uDetN : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D uMap : source_color, filter_linear_mipmap_anisotropic, repeat_enable;         // map of the world, north at v = 0
uniform sampler2D uRelief : filter_linear_mipmap_anisotropic, repeat_enable;
uniform float uMapGain = 1.;
uniform float uPix = .001;      // size of a pixel at a distance of 1 m
uniform vec3 uSizes = vec3(2.); // edges of the grain tiles in m
uniform vec3 uMeans = vec3(.2122);
uniform vec3 uRange = vec3(.03);
uniform vec4 uL1;               // moon dust, roughness, gloss, bump
uniform vec4 uL2;               // bias to the second ground, slope of bare rock, scattering in ice, saturation
uniform vec4 uL3;               // relief, glint, contrast, finest octave of the relief (log2 m)
uniform vec4 uTint;
uniform vec3 uBright;
uniform vec3 uDark;
uniform vec3 uTintA = vec3(1.);
uniform vec3 uTintB = vec3(1.);
uniform vec3 uSkyTint = vec3(1.);
uniform vec3 uCast = vec3(1.);
uniform vec4 uWet;              // wetness, height of the band, relief in the brightness, weight of the wide grain
uniform vec2 uStrata;
uniform vec4 uFern;             // from a height: slope, grain of the relief, contrast of the map - 1, cavity
uniform vec3 uFern2;            // depth of dark units, weight, saturation - 1
uniform vec3 uFernC = vec3(1.);
uniform float uSalt = 0.;
uniform float uSea = -1e9;

varying vec3 vRel;    // relative to the camera; skirts are lit like the edge of the tile
varying vec3 vDir;
varying vec2 vGrid;
varying vec3 vDet;    // ground coordinates wrapped at 1024 m, height
varying vec2 vDet2;   // the same wrapped at 2^21 m
varying float vH;
varying flat ivec2 vLay;   // own layer, layer of the parent
varying flat vec2 vQuad;
varying flat vec3 vAx;
varying flat float vMs;
varying vec3 vSun;    // from fragment() to light(): what the sun gives if nothing near shades

const vec3 FACE_U[6] = {vec3(0., 0., -1.), vec3(0., 0., 1.), vec3(1., 0., 0.), vec3(1., 0., 0.), vec3(1., 0., 0.), vec3(-1., 0., 0.)};
const vec3 LUMA = vec3(.2126, .7152, .0722);

#ifdef PATCH
uniform vec3 uFaceU;   // axis u of the side of the cube
varying vec3 vNormal;
varying vec3 vPoint;   // brightness, share of the sky, cavity
varying vec3 vLocal;   // axes of the place
#ifdef CLIFF
uniform mat3 uRotL;    // axes of the place -> scene axes
uniform vec4 uCl = vec4(1., .18, 6., 0.);   // relief finer than the mesh, brightness of the layers, their mean thickness in m
uniform vec3 uCt = vec3(1.12, 1.14, 1.18);  // colour of the break relative to the dust
uniform vec2 uSplits = vec2(7., 53.);       // ends of the two finest shadow splits in m
varying float vCover;  // cover of dust or snow 0…1
#endif

void vertex() {
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
	vDir = (vRel - uPlanet.xyz) / uPlanet.w;
	vNormal = normalize(mat3(MODEL_MATRIX) * NORMAL);
	vDet = CUSTOM0.xyz;
	vDet2 = vec2(CUSTOM0.w, CUSTOM1.x);
	vPoint = CUSTOM1.yzw;
	vLocal = VERTEX;
#ifdef CLIFF
	vCover = UV.x;
#endif
	vH = CUSTOM0.z;
	vAx = uFaceU;
}
#else
void vertex() {
	vec4 off = tileRow(INSTANCE_ID, 0), det = tileRow(INSTANCE_ID, 1), wide = tileRow(INSTANCE_ID, 2), par = tileRow(INSTANCE_ID, 3);
	ivec2 g = ivec2(VERTEX.xy + .5);
	vec3 rel;
	vec2 grid;
	vH = tilePoint(g, off, wide.w, int(wide.z + .5), rel, grid);
	vLay = ivec2(int(off.w + .5), int(par.z + .5));
	// Otherwise skirts shine through as a dark hairline.
	bool skirt = g.x == 0 || g.y == 0 || g.x == 34 || g.y == 34;
	vRel = skirt ? off.xyz + texelFetch(uPos, ivec3(clamp(g, ivec2(1), ivec2(33)), vLay.x), 0).xyz : rel;
	vDir = (vRel - uPlanet.xyz) / uPlanet.w;
	vGrid = grid / 32.;
	vQuad = par.xy;
	vAx = FACE_U[int(par.w + .5)];
	vMs = det.w;
	vDet = vec3(det.xy + grid / 32. * det.z, vH);
	vDet2 = wide.xy + grid / 32. * det.z;
	// True normal of the surface: Godot moves the point along it before it looks into the shadow map.
	vec3 up = normalize(vDir), T = normalize(vAx - up * dot(vAx, up));
	vec2 nt = texelFetch(uNrm, ivec3(ivec2(grid + .5) * 2, vLay.x), 0).xy;
	NORMAL = mat3(VIEW_MATRIX) * normalize(T * nt.x + cross(up, T) * nt.y + up * sqrt(max(.02, 1. - dot(nt, nt))));
	VERTEX = mat3(VIEW_MATRIX) * rel;
}
#endif

// Periodic noise with P cells: ground coordinates wrap at 1024 m, a straight seam would cut the ground there otherwise.
float vnp(vec2 p, float P) {
	vec2 i = floor(p), f = p - i;
	f = f * f * (3. - 2. * f);
	vec2 a = mod(i, P), b = mod(i + 1., P);
	return mix(mix(h12(a), h12(vec2(b.x, a.y)), f.x), mix(h12(vec2(a.x, b.y)), h12(b), f.x), f.y);
}

struct Det { vec3 a; float h; vec2 n; float ao; };   // ao: fringe of the cracks 0…1 (only with uSalt)

// A set of grain in two scales; the fine one is shifted from place to place, so that nothing repeats.
// l = 0 first ground, 1 second ground, 2 rock.
Det detail(vec2 p, vec2 dx, vec2 dy, float l, float sz, float mean, float dist) {
	float f = sstep(sz * 55., sz * 8., dist);
	bool rock = l > 1.5;   // layers stay level, so rock is not turned
	// Rotation of the grid by (2,1;-1,2): stays periodic across tiles.
	mat2 Q = rock ? mat2(1.) : mat2(vec2(2., -1.), vec2(1., 2.));
	vec2 q = Q * p, dpx = dx / sz, dpy = dy / sz;
	float s2 = max(1., floor(1024. / (sz * 13.) + .5)) / 1024.;
	vec4 a1 = vec4(vec3(mean), .5);
	vec3 n1 = vec3(0., 0., 1.);
	if (uWet.w > 0.) {
		vec2 qx = Q * dx * s2, qy = Q * dy * s2;
		a1 = textureGrad(uDetA, vec3(q * s2, l), qx, qy);
		n1 = textureGrad(uDetN, vec3(q * s2, l), qx, qy).xyz * 2. - 1.;
	}
	vec2 m1 = rock ? n1.xy : vec2(2. * n1.x - n1.y, n1.x + 2. * n1.y) / 2.236;
	vec4 a0 = vec4(vec3(mean), .5);
	vec3 n0 = vec3(0., 0., 1.);
	float rim = 0.;
	if (f > 0.) {
		float v = vnp(p / 8., 128.) * 6., i = floor(v), w = smoothstep(.38, .62, v - i);
		vec2 o0 = vec2(h12(vec2(i, l)), h12(vec2(l + 3., i))), o1 = vec2(h12(vec2(i + 1., l)), h12(vec2(l + 3., i + 1.)));
		if (w < .99) {
			a0 = textureGrad(uDetA, vec3(p / sz + o0, l), dpx, dpy);
			n0 = textureGrad(uDetN, vec3(p / sz + o0, l), dpx, dpy).xyz * 2. - 1.;
		}
		if (w > .01) {
			vec4 b = textureGrad(uDetA, vec3(p / sz + o1, l), dpx, dpy);
			vec3 c = textureGrad(uDetN, vec3(p / sz + o1, l), dpx, dpy).xyz * 2. - 1.;
			a0 = w < .99 ? mix(a0, b, w) : b;
			n0 = w < .99 ? mix(n0, c, w) : c;
		}
		if (uSalt > 0. && l < .5) {
			float j = floor(v + .5);
			vec3 c = vec3(p / sz + vec2(h12(vec2(j, l)), h12(vec2(l + 3., j))), l);
			float lp = log2(max(length(dpx), length(dpy)) * 1024.), lo = max(3.6, lp);
			rim = f * sstep(5.2, 3.4, lp) * smoothstep(0., .13, abs(v - floor(v) - .5)) * smoothstep(.01, .09, textureLod(uDetA, c, lo + 2.4).a - textureLod(uDetA, c, lo).a);
		}
	}
	Det d;
	d.a = mix(vec3(1.), a0.rgb / mean, f) * mix(vec3(1.), a1.rgb / mean, .55 * uWet.w);
	d.h = mix(.5, a0.a, f) * .75 + mix(.5, a1.a, uWet.w) * .25;
	d.n = n0.xy / max(n0.z, .35) * f + m1 / max(n1.z, .35) * .55 * uWet.w;
	d.ao = rim;
	return d;
}

Det blend(Det a, Det b, float w) {
	Det d;
	d.a = mix(a.a, b.a, w);
	d.h = mix(a.h, b.h, w);
	d.n = mix(a.n, b.n, w);
	d.ao = a.ao;
	return d;
}

// Relief without a scale of its own: two neighbouring octaves of the same tile, always about one texel per pixel.
vec3 relief(vec2 p1, vec2 p2, vec3 up, float px) {
	float l = max(uL3.w, log2(px * 860.)), i = floor(l), f = l - i;
	vec3 r = vec3(0.), a = abs(up);
	float mx = max(a.x, max(a.y, a.z)), mi = a.x + a.y + a.z - mx - min(a.x, min(a.y, a.z));
	float edge = (.785398 - atan(mi / mx)) * uPlanet.w;
	vec2 d1x = dFdx(p2), d1y = dFdy(p2);
	for (int k = 0; k < 2; k++) {
		float o = i + float(k), P = exp2(o), w = k == 0 ? 1. - f : f;
		vec2 p = (P > 1000. ? p2 : p1) / P, gx = d1x / P, gy = d1y / P;
		bool odd = mod(o, 2.) > .5;
		if (odd) {
			p = vec2(p.y, -p.x) + .37;
			gx = vec2(gx.y, -gx.x);
			gy = vec2(gy.y, -gy.x);
		}
		vec3 t = textureGrad(uRelief, p, gx, gy).xyz * 2. - 1.;
		if (odd) t.xy = vec2(-t.y, t.x);
		r += t * w * clamp(edge / (P * .12), 0., 1.);
	}
	return r;
}

void fragment() {
#ifdef CLIFF
	// Coarse shadow maps know the relief only roughly: without distance towards the sun it flickers.
	float depth = -(mat3(VIEW_MATRIX) * vRel).z;
	LIGHT_VERTEX = mat3(VIEW_MATRIX) * (vRel + uSunDir * (depth < uSplits.x ? .03 : depth < uSplits.y ? .35 : 4.5));
#else
	LIGHT_VERTEX = mat3(VIEW_MATRIX) * vRel;
#endif
	vec3 V = normalize(-vRel), up = normalize(vDir), Tu = normalize(vAx - up * dot(vAx, up)), Bu = cross(up, Tu);
	float dist = length(vRel);
#if defined(CLIFF)
#ifdef CLIFF_EDGE
	float rest = vCover - .04 - .92 * (.62 * vn3(vLocal * 1.7) + .38 * vn3(vLocal * 6.3));
	if (rest < 0.) discard;
#endif
	float cav = vPoint.z * .6, ch = vPoint.x;
	vec3 Ng = normalize(vNormal);
	float kn = vn3(vLocal * 1.7) * .6 + vn3(vLocal * 5.3) * .4, cover = smoothstep(.30, .70, vCover + (kn - .5) * .55), st0 = 1. - dot(Ng, up);
#ifdef CLIFF_EDGE
	cover = 1.;
#endif
	float bare = (1. - cover) * smoothstep(.05, .22, st0 + (kn - .5) * .1);
#elif defined(PATCH)
	float cav = vPoint.z, ch = vPoint.x;
	vec3 Ng = normalize(vNormal);
#else
	vec4 nt = texture(uNrm, vec3((vGrid * 64. + .5) / 65., float(vLay.x)));
	float mo = morphOf(dist, vMs);
	if (mo > 0.) nt = mix(nt, texture(uNrm, vec3(((vQuad + vGrid) * 32. + .5) / 65., float(vLay.y))), mo);
	float cav = nt.z, ch = nt.w, nq = dot(nt.xy, nt.xy);
	// From a height gentle slopes are exaggerated, steep ones are not.
	vec3 Ng = normalize((Tu * nt.x + Bu * nt.y) * (1. + uFern.x / (1. + 4. * nq)) + up * sqrt(max(.02, 1. - nq)));
#endif
	// Interpolated normals at the outline would point away from the viewer (dark seams).
	float facing = dot(Ng, V);
	if (facing < .06) Ng = normalize(Ng + V * (.06 - facing));

	// Map of the world
	vec2 uv = vec2(atan(-up.z, up.x) / 6.28318530718 + .5, .5 - asin(clamp(up.y, -1., 1.)) / ECHO_PI);
	vec2 dx = dFdx(uv), dy = dFdy(uv);
	dx.x -= floor(dx.x + .5);
	dy.x -= floor(dy.x + .5);
	vec3 macro = worldMap(uMap, uv, dx, dy, mapRow(textureQueryLod(uMap, uv).x, dx, dy, textureSize(uMap, 0))).rgb * uMapGain;
	// From a height: hue of the soft map (the sharp one shows its compression blocks), drawing from the brightness against its surroundings.
	if (uFern2.y > 0.) {
		vec3 mb = worldMapLod(uMap, uv, 3. + max(0., log2(float(textureSize(uMap, 0).x) * max(length(dx), length(dy)) + 1e-6))).rgb * uMapGain;
		mb = max(mix(vec3(dot(mb, LUMA)), mb, 1. + uFern2.z), 0.) * uFernC;
		macro = mix(macro, mb * pow(clamp(dot(macro, LUMA) / max(dot(mb, LUMA), .004), .35, 2.), 1. + uFern.z), uFern2.y);
	}
	vec3 B = normalize(cross(Ng, Tu)), T = cross(B, Ng);
	float slope = 1. - dot(Ng, up), NoV = max(dot(Ng, V), .05), px = dist * uPix / sqrt(NoV);
	// Width across the view (anisotropic filtering takes care of the depth), otherwise structures smear.
	float pr = max(dist * uPix, dist * uPix / (NoV * 9.));
	float rk = uL3.x * mix(uL3.w < 1.5 ? 1. : .8, 1., smoothstep(20., 300., dist)) * sstep(20.5, 18.5, log2(pr * 860.)) * uFern.y;
	vec3 rl = relief(vDet.xy, vDet2, up, pr) * rk;
	ch += rl.z * uWet.z;
#ifdef CLIFF
	rl.xy *= 1. - smoothstep(.12, .4, st0);
#endif

	// Layers per pixel from the height: stay sharp where the normals are coarser than the screen.
	if (uStrata.x > 0.) {
		vec2 hd = vec2(dot(Ng, Tu), dot(Ng, Bu));
		float sl = length(hd), n1 = vnp(vDet2 / 512., 4096.), n2 = vnp(vDet2 / 128., 16384.), n3 = vnp(vDet2 / 32., 65536.);
		hd /= max(sl, 1e-3);
		// Dust covers level places; on slopes the beds are bare.
		float q = uStrata.x * smoothstep(-.5, -.2, ch) * sstep(80., 20., px) * smoothstep(.42, .72, n1 * .5 + n2 * .32 + n3 * .2 + min(sl, .3) * .75);
		float hw = vH + 16. * n1 + 4. * n2;
		for (int k = 0; k < 3; k++) {
			float t = hw / (uStrata.y * (k == 0 ? 4. : k == 1 ? 1. : .23));
			t += .35 * sin(t * 1.7) + .25 * sin(t * .61 + 1.);
			float w = fwidth(t), vis = q * (k == 0 ? .6 : 1.) * (1. - smoothstep(.12, .42, w));
			if (vis > .01) {
				float i = floor(t), f = t - i, step1 = smoothstep(1. - max(w * 1.5, .10), 1., f);
				float a = h12(vec2(i, float(k))), b = h12(vec2(i + 1., float(k))), st = smoothstep(.02, .1, sl);
				ch += vis * ((mix(a, b, step1) - .5) * .75 - .3 * sstep(.16 + w, 0., f) * st);
				rl.xy -= hd * smoothstep(1. - max(w * 3., .2), 1. - w, f) * st * vis * .5;
			}
		}
	}

	// Grain
	vec3 ddx = dFdx(vDet), ddy = dFdy(vDet), dc = vec3(1.);
	float near = sstep(uSizes.x * 260., uSizes.x * 40., dist), dh = .5, wr = 0., rim = 0., lay = 0.;
	vec2 dn = vec2(0.);
	if (near > 0.) {
		Det D;
		D.a = vec3(1.);
		D.h = .5;
		D.n = vec2(0.);
		D.ao = 0.;
		float v = vnp(vDet.xy / 32., 32.) * .55 + vnp(vDet.xy / 8. + 17., 128.) * .45, ws = smoothstep(.46, .60, v + uL2.x + cav * .25);
		if (ws < .97) {
			D = detail(vDet.xy, ddx.xy, ddy.xy, 0., uSizes.x, uMeans.x, dist);
			D.a *= uTintA;
			rim = D.ao * (1. - ws);
		}
		if (ws > .03) {
			Det d = detail(vDet.xy + 31.7, ddx.xy, ddy.xy, 1., uSizes.y, uMeans.y, dist);
			d.a *= uTintB;
			ws = ws < .97 ? smoothstep(.25, .75, ws + (d.h - D.h) * .6) : 1.;
			D = blend(D, d, ws);
			lay = step(.5, ws);
		}
#ifdef CLIFF
		wr = smoothstep(.10, .30, slope);
		float layer = 1., size = uSizes.y * 1.9, mean = uMeans.y;
#else
		wr = smoothstep(uL2.y, uL2.y + .08, slope + (D.h - .5) * .05 + cav * .03);
		float layer = 2., size = uSizes.z, mean = uMeans.z;
#endif
		if (wr > .003) {
			// Always projected from the side: so layers run level around the slope.
			Det d;
			float bx = smoothstep(-.12, .12, abs(dot(Ng, Tu)) - abs(dot(Ng, Bu)));
			if (bx < .98) {
				d = detail(vDet.xz, ddx.xz, ddy.xz, layer, size, mean, dist);
				d.n.y *= -sign(dot(Ng, Bu));
			}
			if (bx > .02) {
				Det side = detail(vDet.yz, ddx.yz, ddy.yz, layer, size, mean, dist);
				side.n = vec2(-sign(dot(Ng, Tu)) * side.n.y, side.n.x);
				d = bx < .98 ? blend(d, side, bx) : side;
			}
			d.n *= .7;
			D = blend(D, d, wr);
		}
		dc = D.a;
		dh = D.h;
		dn = D.n * near;
	}
	vec2 gr = rl.xy * (1. - .3 * near) - dn * uL1.w;
	vec3 N = normalize(Ng - T * gr.x - B * gr.y);
	facing = dot(N, V);
	if (facing < .04) N = normalize(N + V * (.04 - facing));

#ifdef CLIFF
	vec4 kl = vec4(0.);
	float cr = 0.;
	if (bare > .01) {
		kl = kluft(vLocal, transpose(uRotL) * Ng, px, cr);
		vec3 g = uRotL * kl.xyz;
		N = normalize(N - (g - N * dot(g, N)) * bare * uCl.x);
		facing = dot(N, V);
		if (facing < .04) N = normalize(N + V * (.04 - facing));
	}
#endif

	// Colour: the map gives the hue, the height function bright and dark units, the grain the rest.
	const vec3 third = vec3(.3333);
	float dl = dot(dc, third), tw = uTint.a * sstep(6000., 60., dist);
	vec3 alb = mix(macro, uTint.rgb * (.6 + .4 * dot(macro, third) / max(.02, dot(uTint.rgb, third))), tw);
	alb *= brightness(clamp(ch, -1., 1.), uBright, pow(uDark, vec3(1. + uFern2.x)));
	alb *= mix(vec3(1.), pow(max(mix(vec3(dl), dc, .6), .05), vec3(uL3.z)), near);
	alb *= 1. + cav * (.10 + uFern.w);
	if (uSalt > 0.) {   // strong in the crack, paler towards the fringe; in places only a trace
		float a = smoothstep(.36, .62, vnp(vDet.xy / 8. + 5., 128.) * .55 + vnp(vDet.xy / 32., 32.) * .45);
		float g = max(max(sstep(-.05, -.32, cav), sstep(.34, .26, dh)) * sstep(20., 6., dist), rim);
		alb *= mix(vec3(1.), mix(uDark, uDark * uDark, g), uSalt * min(1., g * (.75 + .35 * a) + .1 * a * near));
	}
#ifdef CLIFF
	if (bare > .01) {   // layers: of uneven thickness, shifted, hidden in places; bright fresh breaks, dark cracks
		vec3 lw = vLocal * vec3(.045, .02, .045);
		float wy = vLocal.y + 5. * vn3(lw) + 1.3 * vn3(vLocal * vec3(.21, .1, .21) + 3.), t = wy / uCl.z;
		float l1 = vn2(vec2(t, 1.5)), l2 = vn2(vec2(t * 3.7, 9.5)), mk = smoothstep(.35, .65, vn3(vLocal * vec3(.09, .06, .09) + 11.));
		float la = ((l1 - .5) * 1.3 + (l2 - .5) * .6 * mk) * uCl.y;
		float fresh = smoothstep(.52, .72, vn3(vLocal * vec3(.33, .27, .33) + 5.) * .6 + vn3(vLocal * 1.3 + 2.) * .4);
		vec3 ice = uCt * (1. + la) * (.90 + .22 * fresh) * (1. + kl.w * .22);
		alb *= mix(vec3(1.), ice * (1. - .55 * cr), bare);
	}
#endif
	alb *= uCast;
	alb = max(mix(vec3(dot(alb, LUMA)), alb, uL2.w), 0.);
	vec4 M = vec4(uL1.x, clamp(uL1.y * (.85 + .3 * dh), .06, 1.), uL1.z, uL2.z * (1. - .6 * wr));
	if (uWet.x > 0.) {
		float w = uWet.x * max(sstep(uSea + uWet.y, uSea + uWet.y * .1, vH + (dh - .5) * .5), .55 * sstep(-.25, -.8, ch));
		w *= sstep(.75, .35, dh) * .6 + .4;
		alb *= mix(1., .42, w);
		M.y = mix(M.y, .17, w);
		M.z = mix(M.z, 1., w);
		N = normalize(mix(N, Ng, w * .6));
		// Below the liquid the ground does not mirror, its surface does.
		M.z *= mix(1., smoothstep(uSea - .05, uSea, vH), sstep(40000., 20000., dist));
	}

	// Sun: mountains and the horizon of the body here, everything near in light().
	float gn = dot(Ng, uSunDir), fp = dist * uPix / NoV, fg = .2 * smoothstep(5000., 30000., fp);
	float sh = gn > -.12 ? smoothstep(-.03 - fg, .05 - fg * .5, gn) : 0.;
	if (sh > 0.) sh *= farShadow(vRel + Ng * 6., up, fp);
	sh *= smoothstep(-.09, 0., dot(up, uSunDir) + .045);
#ifdef MICRO
	// Small shadows of crumbs and pebbles: a short march through the height picture of the fine grain.
	if (sh > 0. && dist < 14. && wr < .5) {
		float lz = max(dot(uSunDir, Ng), .05), sz = lay > .5 ? uSizes.y : uSizes.x, hr = lay > .5 ? uRange.y : uRange.x;
		vec2 st = vec2(dot(uSunDir, T), dot(uSunDir, B)), p = lay > .5 ? vDet.xy + 31.7 : vDet.xy;
		float i = floor(vnp(p / 8., 128.) * 6. + .5), lod = max(0., log2(px / (sz / 1024.)));
		vec2 o = vec2(h12(vec2(i, lay)), h12(vec2(lay + 3., i)));
		if (lod < 3.5) {
			float flat1 = max(length(st), 1e-3), len = min(hr * .8 / lz * length(st), .22), occ = 0.;
			float h0 = textureLod(uDetA, vec3(p / sz + o, lay), lod).a, j = h12(FRAGCOORD.xy);
			vec2 dir = st / flat1;
			for (int k = 0; k < 6; k++) {
				float t = (float(k) + .25 + .75 * j) / 6.;
				t *= t;
				float q = textureLod(uDetA, vec3((p + dir * len * t) / sz + o, lay), lod).a;
				occ = max(occ, ((q - h0) * hr - len * t * lz / flat1) / (hr * .22 + len * t * .12));
			}
			sh *= 1. - .85 * clamp(occ, 0., 1.) * sstep(14., 7., dist) * sstep(3.5, 2., lod);
		}
	}
#endif
#ifdef CLIFF
	sh *= mix(1., smoothstep(.0, .55, vPoint.y), .55) * (1. - .55 * cr * bare);
#endif
	vec3 sun = surfBRDF(alb, N, V, uSunDir, M);
	// Glint: single crystal facets in a grid of the size of pixels.
	if (uL3.y > 0. && dist < 60. && sh > 0.) {
		float gs = exp2(ceil(log2(max(px * 1.6, .004))));
		vec2 c = floor(vDet.xy / gs), f = fract(vDet.xy / gs) - .5;
		vec3 r = vec3(h12(c), h12(c + 71.3), h12(c + 153.7)), gN = normalize(N + (T * (r.x - .5) + B * (r.y - .5)) * 1.5);
		sun += uL3.y * smoothstep(.9990, .9999, dot(gN, normalize(uSunDir + V))) * step(.55, r.z) * sstep(.25, .02, dot(f, f)) * 3. * sstep(60., 15., dist);
	}
	vSun = sun * uSunColor * sh;

	// Surroundings: sky, light from ground or planet, cavities; in ice shadows stay bluish and bright.
	float ao = clamp(1. + cav * (.5 - .6 * uL2.z), .45, 1.) * mix(1., .55 + .9 * dh, .5 * near), ha = .5 + .5 * dot(normalize(N + Ng), up);
#ifdef PATCH
	ao *= vPoint.y;
#endif
#ifdef CLIFF
	ao *= 1. - .6 * cr * bare;
#endif
	vec3 am = uAmbSky * skyVis(N, up) + uAmbGround * (.09 + .71 * (1. - ha));
#ifdef VOLUME
	float skyShare;
	am = volAmb(vLocal, N, am, skyShare);
#endif
	am *= ao;
	vec3 col = alb / ECHO_PI * am * (1. + M.w * vec3(-.05, -.02, .17));
	float fr = (.04 + .96 * pow(1. - max(dot(N, V), 0.), 5.)) * M.z * (1. - M.y * .8);
#ifdef PATCH
	fr *= vPoint.y;
#endif
#ifdef VOLUME
	fr *= skyShare;
#endif
	col += uAmbSky * uSkyTint * fr * smoothstep(-.1, .3, dot(reflect(-V, N), up)) / ECHO_PI;
#ifdef CLIFF
	{   // The sunlit ground around shines faintly into the shaded sides, which would have no shape otherwise.
		vec3 hs0 = normalize(uSunDir - up * dot(uSunDir, up) + up * .02);
		float bo = max(0., .45 - .55 * dot(N, hs0) - .15 * dot(N, up)) * smoothstep(-.05, .3, dot(up, uSunDir));
		col += alb / ECHO_PI * uSunColor * bo * .055 * (bare + .35) * vPoint.y * (1. - .5 * cr);
	}
#endif
	for (int i = 0; i < 2; i++) {
		vec3 L, light = lampIrradiance(i, vRel, L);
		if (light.r + light.g + light.b > 0.) col += surfBRDF(alb, N, V, L, M) * light;
	}
#ifdef CLIFF_EDGE
	{   // the thin edge lets the ice shine through
		vec3 through = mix(vec3(.74, .80, .86), vec3(1.), smoothstep(0., .45, rest));
		col *= through;
		vSun *= through;
	}
#endif
	ALBEDO = vec3(0.);
	SPECULAR = 0.;
	ROUGHNESS = 1.;
	EMISSION = col;
}

void light() {
	if (LIGHT_IS_DIRECTIONAL) SPECULAR_LIGHT += vSun * ATTENUATION;
}
