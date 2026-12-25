type Fn = (p: any) => void;
/** Einfacher, typarmer Ereignisbus. Ereignisnamen: siehe docs/ENGINE.md */
export class Events {
  private m = new Map<string, Set<Fn>>();
  on(n: string, f: Fn) { let s = this.m.get(n); if (!s) this.m.set(n, (s = new Set())); s.add(f); return () => s!.delete(f); }
  once(n: string, f: Fn) { const off = this.on(n, (p) => { off(); f(p); }); return off; }
  emit(n: string, p?: any) { const s = this.m.get(n); if (s) for (const f of [...s]) f(p); }
  wait(n: string) { return new Promise<any>((r) => this.once(n, r)); }
}
