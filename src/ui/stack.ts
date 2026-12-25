/** Beschriftung einer Marke: Punkt (x, y nach unten), Größe der Schrift, Abstand Punkt–Unterkante. `up` = um so viel höher, damit nichts übereinander liegt */
export interface Tag { x: number; y: number; w: number; h: number; gap: number; up: number }
/** Von unten nach oben: Jede Beschriftung weicht nach oben aus, bis sie weder eine andere noch einen fremden Punkt verdeckt. `dot` = Halbmesser der Punkte, `top` = oberer Bildrand, `max` = höchstens so weit, sonst bleibt sie, wo sie ist. `fixed` = was schon dasteht (links, rechts, oben, unten) */
export function stack(L: Tag[], dot: number, top: number, max: number, fixed: readonly number[][] = []) {
  L.sort((a, b) => b.y - a.y || a.x - b.x); const box: number[][] = L.map((t) => [t.x - dot, t.x + dot, t.y - dot, t.y + dot]), pad = dot * 0.6; box.push(...fixed);
  L.forEach((t, k) => {
    let up = 0; for (let turn = 0; turn < 12; turn++) { const lo = t.y - t.gap - up, hi = lo - t.h; let push = 0; box.forEach((b, i) => { if (i !== k && b[0] < t.x + t.w / 2 && b[1] > t.x - t.w / 2 && b[2] < lo + pad && b[3] > hi - pad) push = Math.max(push, lo + pad - b[2]); }); if (!push) break; up += push + 0.5; }
    t.up = up > max || t.y - t.gap - up - t.h < top ? 0 : up; const lo = t.y - t.gap - t.up; box.push([t.x - t.w / 2, t.x + t.w / 2, lo - t.h, lo]);
  });
}
