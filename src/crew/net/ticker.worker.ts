/** Takt für verborgene Tabs, dort drosselt der Browser die Seite: alle 50 ms eine Nachricht, solange die letzte Anweisung `true` war (docs/CREW.md 3.7). `0` von der Seite heißt fertig; vorher kommt keine neue, sonst staute sich der Takt auf langsamen Rechnern */
let h: ReturnType<typeof setInterval> | undefined, busy = false; self.onmessage = (e: MessageEvent) => { busy = false; if (e.data === 0) return; clearInterval(h); if (e.data === true) h = setInterval(() => { if (busy) return; busy = true; (self as any).postMessage(0); }, 50); };
export { };
