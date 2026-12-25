// atmosphere.json: the processor side of render/atmosphere.ts · agx.json: the end of the picture pipeline (tone curve) in doubles
import { Color } from 'three';
import { Atmosphere } from '../../../src/render/atmosphere';
import { BODIES } from '../../../src/world/bodies';
import pipelineSource from '../../../src/render/pipeline.ts?raw';
import type { Context, Instance } from './common';

type Rgb = [number, number, number];
const SUN_COSINES = [-1, -0.5, -0.2, -0.1, -0.05, -0.02, -0.01, -0.005, 0, 0.005, 0.01, 0.02, 0.05, 0.1, 0.2, 0.35, 0.5, 0.7, 0.85, 1];
const HEIGHT_SHARES = [0, 0.001, 0.01, 0.05, 0.1, 0.2, 0.35, 0.5, 0.75, 0.99, 1, 1.5, 10];

export default async function (c: Context, me: Instance) {
  me.run(() => {
    c.write('atmosphere.json.gz', atmospheres());
    c.write('agx.json', agx());
  });
}

function atmospheres() {
  const color = new Color(), rgb = () => [color.r, color.g, color.b];
  const bodies = BODIES.filter((b) => b.atmo).map((b) => {
    const a = new Atmosphere(b), base = b.atmo!.base ?? 0;
    const heights = [-500, ...HEIGHT_SHARES.map((s) => s * b.atmo!.top), ...(base ? [base, base + 1000] : [])];
    return {
      id: b.id, R: b.R, params: b.atmo,
      rows: heights.flatMap((h) => SUN_COSINES.map((mu) => {
        a.sunTransmittance(h, mu, color);
        const sun = rgb();
        a.skyIrradiance(h, mu, color);
        return [h, mu, ...sun, ...rgb()];
      })),
      air: heights.map((h) => [h, a.density(h), a.pressure(h)]),
    };
  });
  return { columns: ['height', 'mu', 'sunR', 'sunG', 'sunB', 'skyR', 'skyG', 'skyB'], airColumns: ['height', 'density', 'pressure'], bodies };
}

// ---- Port of the FINAL shader in render/pipeline.ts, without bloom, flare, vignette, grain, hurt and fade ----
/** These pieces must still be in the shader word for word, otherwise the port below is out of date. */
const EXPECTED = [
  'vec3 agx(vec3 v){ const mat3 M=mat3(.842479062253094,.0423282422610123,.0423756549057051,.0784335999999992,.878468636469772,.0784336,.0792237451477643,.0791661274605434,.879142973793104); v=M*v; v=clamp(log2(max(v,1e-10)),-12.47393,4.026069); v=(v+12.47393)/16.5; vec3 x2=v*v,x4=x2*x2; return 15.5*x4*x2-40.14*x4*v+31.96*x4-6.868*x2*v+.4298*x2+.1191*v-.00232; }',
  'vec3 agxE(vec3 v){ const mat3 M=mat3(1.19687900512017,-.0528968517574562,-.0529716355144438,-.0980208811401368,1.15190312990417,-.0980434501171241,-.0990297440797205,-.0989611768448433,1.15107367264116); return M*v; }',
  'vec3 x=agx(col); float l=dot(x,vec3(.2126,.7152,.0722)); x=pow(max(x*uGradeGain+uGradeLift*(1.-x),0.),vec3(uCon)); l=dot(x,vec3(.2126,.7152,.0722)); x=l+(x-l)*uSat; x=agxE(x); x=clamp(x,0.,1.);',
  'contrast = 1.09;', 'saturation = 1.12;', 'lift = new Vector3(0, 0, 0)', 'gain = new Vector3(1, 1, 1)',
];
const IN = [0.842479062253094, 0.0423282422610123, 0.0423756549057051, 0.0784335999999992, 0.878468636469772, 0.0784336, 0.0792237451477643, 0.0791661274605434, 0.879142973793104];
const OUT = [1.19687900512017, -0.0528968517574562, -0.0529716355144438, -0.0980208811401368, 1.15190312990417, -0.0980434501171241, -0.0990297440797205, -0.0989611768448433, 1.15107367264116];
const LUMA: Rgb = [0.2126, 0.7152, 0.0722];
/** GLSL matrices are written column by column */
const times = (m: number[], v: Rgb) => [0, 1, 2].map((r) => m[r] * v[0] + m[3 + r] * v[1] + m[6 + r] * v[2]) as Rgb;
const map = (v: Rgb, f: (x: number) => number) => v.map(f) as Rgb;
const curve = (v: Rgb) => map(times(IN, v), (x) => {
  const t = (Math.min(4.026069, Math.max(-12.47393, Math.log2(Math.max(x, 1e-10)))) + 12.47393) / 16.5, t2 = t * t, t4 = t2 * t2;
  return 15.5 * t4 * t2 - 40.14 * t4 * t + 31.96 * t4 - 6.868 * t2 * t + 0.4298 * t2 + 0.1191 * t - 0.00232;
});

function agx() {
  for (const piece of EXPECTED) if (!pipelineSource.includes(piece)) throw new Error('render/pipeline.ts has changed, adapt the port: ' + piece.slice(0, 80));
  const greys = Array.from({ length: 32 }, (_, i) => 2 ** (-10 + (i * 16) / 31)).map((x) => [x, x, x] as Rgb);
  const hues: Rgb[] = [[1, 0, 0], [0, 1, 0], [0, 0, 1], [1, 1, 0], [0, 1, 1], [1, 0, 1], [1, 0.45, 0.12], [0.2, 0.5, 1]];
  const colours = [0.02, 0.18, 1, 8].flatMap((k) => hues.map((h) => map(h, (x) => x * k)));
  const looks = [{ contrast: 1.09, saturation: 1.12 }, { contrast: 1, saturation: 1 }, { contrast: 1.24, saturation: 1.12 }];
  const samples = [[0, 0, 0] as Rgb, ...greys, ...colours].map((color) => {
    const afterCurve = curve(color);
    return {
      in: color, afterCurve,
      out: looks.map(({ contrast, saturation }) => {
        const graded = map(afterCurve, (x) => Math.pow(Math.max(x, 0), contrast)), l = graded[0] * LUMA[0] + graded[1] * LUMA[1] + graded[2] * LUMA[2];
        return map(times(OUT, map(graded, (x) => l + (x - l) * saturation)), (x) => Math.min(1, Math.max(0, x)));
      }),
    };
  });
  return {
    order: ['colour of the scene (linear), aberration', 'mix(colour, bloom / 6, bloomK)', 'plus lens flare', 'times measured exposure * exposureBias * sceneGain', 'times vignette', '1 agx(): inset matrix, log2 between -12.47393 and 4.026069, polynomial (= afterCurve)', '2 pow(max(x * gain + lift * (1 - x), 0), contrast)', '3 saturation around the luma .2126 .7152 .0722', '4 agxE(): outset matrix', '5 clamp to 0..1 (= out)', 'grain, hurt, fade; written to an 8 bit target without any further encoding, alpha = luma .299 .587 .114 for FXAA'],
    exposure: 1, lift: [0, 0, 0], gain: [1, 1, 1], looks, inset: IN, outset: OUT, matrixOrder: 'column by column',
    samples,
  };
}
