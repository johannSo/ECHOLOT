// A canvas that only listens, for the pages of the displays (cockpit, cabin of the capsule).
export const round = (x: number) => Math.round(x * 1e3) / 1e3;

/** #rrggbbaa of what the page wrote */
function colour(s: string) {
  const rgba = /^rgba\((\d+),(\d+),(\d+),([-\d.e]+)\)$/.exec(s);
  if (rgba) return [...rgba.slice(1, 4).map(Number), Math.round(Math.min(1, Math.max(0, Number(rgba[4]))) * 255)].map((x) => x.toString(16).padStart(2, '0')).join('');
  const rgb = /^rgb\((\d+),(\d+),(\d+)\)$/.exec(s);
  if (rgb) return rgb.slice(1).map((x) => Number(x).toString(16).padStart(2, '0')).join('') + 'ff';
  const h = s.slice(1), full = h.length === 3 ? [...h].map((x) => x + x).join('') : h;
  return (full.length === 6 ? full + 'ff' : full).toLowerCase();
}

/** Listens like a canvas. Coordinates are recorded in pixels, after all turns and shifts. */
export class Listener {
  texts: unknown[] = []; strokes: unknown[] = []; fills: unknown[] = []; shades: unknown[] = [];
  m = [1, 0, 0, 1, 0, 0]; saved: any[] = []; path: (string | number)[] = []; dash: number[] = [];
  font = ''; textAlign = 'left'; textBaseline = ''; fillStyle: any = '#000'; strokeStyle = '#000'; lineWidth = 1; globalAlpha = 1; lineJoin = ''; lineCap = '';
  at(x: number, y: number) { const m = this.m; return [round(m[0] * x + m[2] * y + m[4]), round(m[1] * x + m[3] * y + m[5])]; }
  get k() { return Math.hypot(this.m[0], this.m[1]); }
  setTransform(...m: number[]) { this.m = m; }
  transform(a: number, b: number, c: number, d: number, e: number, f: number) { const m = this.m; this.m = [m[0] * a + m[2] * b, m[1] * a + m[3] * b, m[0] * c + m[2] * d, m[1] * c + m[3] * d, m[0] * e + m[2] * f + m[4], m[1] * e + m[3] * f + m[5]]; }
  translate(x: number, y: number) { this.transform(1, 0, 0, 1, x, y); }
  rotate(a: number) { this.transform(Math.cos(a), Math.sin(a), -Math.sin(a), Math.cos(a), 0, 0); }
  scale(x: number, y: number) { this.transform(x, 0, 0, y, 0, 0); }
  save() { const { m, font, textAlign, fillStyle, strokeStyle, lineWidth, globalAlpha } = this; this.saved.push({ m, font, textAlign, fillStyle, strokeStyle, lineWidth, globalAlpha }); }
  restore() { Object.assign(this, this.saved.pop()); }
  setLineDash(d: number[]) { this.dash = d; }
  beginPath() { this.path = []; }
  moveTo(x: number, y: number) { this.path.push('M', ...this.at(x, y)); }
  lineTo(x: number, y: number) { this.path.push(this.path.length ? 'L' : 'M', ...this.at(x, y)); }
  closePath() {}
  arc(x: number, y: number, r: number) { this.path.push('A', ...this.at(x, y), round(r * this.k)); }
  rect() { this.path.push('R'); }
  clip() {}
  createLinearGradient() { return { addColorStop() {} }; }
  createRadialGradient(x0: number, y0: number, r0: number, x1: number, y1: number, r1: number) {
    const shade: unknown[] = [...this.at(x0, y0), round(r0 * this.k), ...this.at(x1, y1), round(r1 * this.k)];
    this.shades.push(shade);
    return { addColorStop: (_: number, s: string) => shade.push(colour(s)) };
  }
  fill() { if (typeof this.fillStyle === 'string') this.fills.push([colour(this.fillStyle), ...this.path]); }
  fillRect(x: number, y: number, w: number, h: number) { if (typeof this.fillStyle === 'string') this.fills.push([colour(this.fillStyle), 'R', ...this.at(x, y), ...this.at(x + w, y + h)]); }
  strokeRect(x: number, y: number, w: number, h: number) { this.strokes.push([colour(this.strokeStyle), round(this.lineWidth * this.k), 1, 0, 'M', ...this.at(x, y), 'L', ...this.at(x + w, y), 'L', ...this.at(x + w, y + h), 'L', ...this.at(x, y + h)]); }
  stroke() { this.strokes.push([colour(this.strokeStyle), round(this.lineWidth * this.k), this.globalAlpha, this.dash.length, ...this.path]); }
  /** B612 Mono: every sign is 0.65 em wide, except for those it lacks (Canvas2D.cs) */
  measureText(s: string) { const size = Number(/ ([\d.]+)px/.exec(this.font)![1]); return { width: [...s].reduce((w, z) => w + (z === '₂' || z === '₄' ? 0.65 * 0.62 : z === '∞' ? 0.8 : z === '\u2009' ? 0.2 : 0.65), 0) * size }; }
  fillText(s: string, x: number, y: number) { const f = /^(?:(\d+) )?([\d.]+)px/.exec(this.font)!; this.texts.push([s, ...this.at(x, y), round(Number(f[2]) * this.k), this.textAlign, f[1] === '700', colour(this.fillStyle)]); }
}
