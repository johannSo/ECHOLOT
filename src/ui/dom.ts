/** Kleine DOM-Hilfen: kein Framework, keine Zuweisung ohne Änderung (spart Layout). */
type Kid = Node | string | number | null | undefined | false | Kid[];
type Attrs = Record<string, any> | null;
const NS = 'http://www.w3.org/2000/svg';
function fill(e: Element, a: Attrs, kids: Kid[]) {
  if (a) for (const k in a) { const v = a[k]; if (v == null || v === false) continue; if (k.startsWith('on')) e.addEventListener(k.slice(2), v); else if (k === 'html') e.innerHTML = v; else e.setAttribute(k, v === true ? '' : String(v)); }
  const put = (k: Kid) => { if (k == null || k === false) return; if (Array.isArray(k)) k.forEach(put); else e.append(k instanceof Node ? k : String(k)); }; put(kids);
}
export function h<K extends keyof HTMLElementTagNameMap>(tag: K, a?: Attrs, ...kids: Kid[]): HTMLElementTagNameMap[K] { const e = document.createElement(tag); fill(e, a ?? null, kids); return e; }
export function s(tag: string, a?: Attrs, ...kids: Kid[]): SVGElement { const e = document.createElementNS(NS, tag); fill(e, a ?? null, kids); return e as SVGElement; }
/** Text nur schreiben, wenn er sich ändert */
export function txt(e: Element & { _t?: string }, t: string) { if (e._t !== t) { e._t = t; e.textContent = t; } }
/** Zahl in Dicktengleicher Schrift: Komma und Punkt enger setzen */
export const tight = (t: string) => t.replace(/[.,](?=\d)/g, '<i>$&</i>').replace(/\u00a0/g, '<i class="s">\u00a0</i>');
export function ntxt(e: Element & { _t?: string }, t: string) { if (e._t !== t) { e._t = t; if (/[.,\u00a0]/.test(t)) e.innerHTML = tight(t); else e.textContent = t; } }
export function show(e: HTMLElement & { _s?: boolean }, on: boolean, cls = 'on') { if (e._s !== on) { e._s = on; e.classList.toggle(cls, on); } }
export function css(e: HTMLElement & Record<string, any>, k: string, v: string) { const c = '_c' + k; if (e[c] !== v) { e[c] = v; if (k[0] === '-') e.style.setProperty(k, v); else (e.style as any)[k] = v; } }
/** Canvas auf Anzeigegröße × Pixelverhältnis bringen; liefert Kontext in CSS-Pixeln */
/** u: Pixel je Zeicheneinheit, damit Striche auf großen Schirmen mitwachsen */
export function fit(c: HTMLCanvasElement, w: number, ht: number, u = 1): CanvasRenderingContext2D { const d = Math.min(2, devicePixelRatio || 1) * u, W = Math.round(w * d), H = Math.round(ht * d); if (c.width !== W || c.height !== H) { c.width = W; c.height = H; } const x = c.getContext('2d')!; x.setTransform(d, 0, 0, d, 0, 0); return x; }
/** Größe eines rem in Pixeln */
export const rem = () => parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
export const C = { ink: '#EDE6D6', sig: '#FF7A33', ear: '#8FB7C9', dim: 'rgba(237,230,214,.66)', faint: 'rgba(237,230,214,.3)', hair: 'rgba(237,230,214,.16)' };
