/** Tastatur, Maus (Pointer Lock) und Gamepad, abstrahiert zu Aktionen. */
export const DEFAULT_BINDINGS: Record<string, string[]> = {
  forward: ['KeyW', 'ArrowUp'], back: ['KeyS', 'ArrowDown'], left: ['KeyA', 'ArrowLeft'], right: ['KeyD', 'ArrowRight'],
  up: ['Space'], down: ['KeyC'] /* nicht Strg: Strg+W schließt den Tab */, rollLeft: ['KeyQ'], rollRight: ['KeyE'],
  boost: ['ShiftLeft', 'ShiftRight'], brake: ['KeyX'], interact: ['KeyF'], scan: ['KeyR', 'Mouse0'],
  gear: ['KeyG'], lights: ['KeyL'], view: ['KeyV'], map: ['KeyM'], log: ['KeyJ', 'Tab'], autoland: ['KeyB'], cruise: ['KeyT'],
  horizon: ['KeyH'], receiver: ['KeyN'], photo: ['KeyP'], visor: ['KeyO'], pause: ['Escape'], decouple: ['KeyZ'], help: ['F1'], skip: ['Enter'],
  /* nur im gemeinsamen Spiel gefragt */ seat1: ['Digit1'], seat2: ['Digit2'], seat3: ['Digit3'], seat4: ['Digit4'], mark: ['KeyK', 'Mouse1'], phrase: ['KeyU'], group: ['KeyI'],
};
export class Input {
  down = new Set<string>(); private pressedQ = new Set<string>();
  mouseDX = 0; mouseDY = 0; wheel = 0; mouseButtons = 0;
  locked = false; enabled = true; sensitivity = 1; invertY = false;
  /** virtuelle Eingabe für Tests/Autopilot: Aktion → Wert */
  virtual: Record<string, number> = {};
  /** gemeinsames Spiel: diese Aktionen gelten gerade nicht (Abheben, solange jemand fehlt); raw() fragt trotzdem */ readonly mute = new Set<string>();
  /** gemeinsames Spiel: Back am Gamepad kurz = Karte (beim Loslassen), gehalten = Zurufe */ team = false; private backT = 0; private tap = false;
  /** gemeinsames Spiel: Zurufrad offen, die Maus wählt, der Blick steht */ still = false;
  private pad: Gamepad | null = null; private padPrev: boolean[] = [];
  constructor(private el: HTMLElement) {
    window.addEventListener('keydown', (e) => {
      if ((e.target as HTMLElement)?.tagName === 'INPUT') return;
      if (['Tab', 'F1', 'Space', 'ArrowUp', 'ArrowDown'].includes(e.code)) e.preventDefault();
      if (!e.repeat) { this.down.add(e.code); this.pressedQ.add(e.code); }
    });
    window.addEventListener('keyup', (e) => this.down.delete(e.code));
    window.addEventListener('blur', () => { this.down.clear(); this.mouseButtons = 0; });
    window.addEventListener('mousemove', (e) => { if (this.locked) { this.mouseDX += e.movementX; this.mouseDY += e.movementY; } });
    window.addEventListener('mousedown', (e) => { if (this.locked) { this.mouseButtons |= 1 << e.button; this.pressedQ.add('Mouse' + e.button); } });
    window.addEventListener('mouseup', (e) => { this.mouseButtons &= ~(1 << e.button); });
    window.addEventListener('wheel', (e) => { if (this.locked) this.wheel += Math.sign(e.deltaY); }, { passive: true });
    document.addEventListener('pointerlockchange', () => { this.locked = document.pointerLockElement === this.el; if (!this.locked) this.mouseButtons = 0; });
  }
  /** Chrome sperrt nach Esc für gut eine Sekunde: einmal nachfassen, sonst bittet die Oberfläche um einen Klick */
  lock(again = true) { const fail = () => { if (again) setTimeout(() => { if (this.enabled && !this.locked && document.hasFocus()) this.lock(false); }, 1350); }; try { const p = this.el.requestPointerLock() as any; p?.catch?.(fail); } catch { fail(); } }
  unlock() { if (document.pointerLockElement) document.exitPointerLock(); }
  /** gehalten (0..1) */
  held(a: string): number { return this.mute.size && this.mute.has(a) ? 0 : this.raw(a); }
  /** wie held, auch wenn die Aktion gerade stumm ist */
  raw(a: string): number {
    if (this.virtual[a]) return this.virtual[a];
    if (!this.enabled) return 0;
    for (const k of DEFAULT_BINDINGS[a] ?? []) if (this.down.has(k) || (this.locked && k.startsWith('Mouse') && this.mouseButtons & (1 << +k[5]))) return 1;
    return this.padHeld(a);
  }
  axis(neg: string, pos: string) { return this.held(pos) - this.held(neg); }
  /** in diesem Frame gedrückt */
  pressed(a: string): boolean {
    if (this.taken.has(a)) return false; if (this.pressedV.has(a)) return true;
    if (!this.enabled && a !== 'pause') return false;
    for (const k of DEFAULT_BINDINGS[a] ?? []) if (this.pressedQ.has(k)) return true;
    return this.padPressed(a);
  }
  private pressedV = new Set<string>();
  press(a: string) { this.pressedV.add(a); }
  private taken = new Set<string>(); /** Druck ist für dieses Bild verbraucht: wer später an der Reihe ist, sieht ihn nicht mehr */ take(a: string) { this.taken.add(a); }
  private static PAD: Record<string, number> = { interact: 0, skip: 1, scan: 2, view: 3, rollLeft: 4, rollRight: 5, boost: 10, brake: 11, map: 8, pause: 9, lights: 12, gear: 13, receiver: 14, autoland: 15, /* wer sie liest, entscheidet: Bremse am Steuer, Marke sonst */ mark: 11 };
  /** erstes Gamepad mit Standardbelegung (Lenkräder, Pedale und alte Zweiachser liefern sonst NaN) */
  static activePad(): Gamepad | null { for (const p of navigator.getGamepads?.() ?? []) if (p?.connected && p.mapping === 'standard' && p.axes.length >= 4) return p; return null; }
  /** zuletzt am Gamepad gespielt */ padUsed = -1e9; /** Hinweise nennen gerade die Knöpfe des Gamepads statt der Tasten */ get onPad() { return performance.now() - this.padUsed < 8000; }
  /** Die Trigger sind analog: gedrückt gelten sie ab einem Drittel des Wegs (steigen, zu Fuß springen) */ private static hit = (b: GamepadButton | undefined, i: number) => (i === 6 || i === 7 ? (b?.value ?? 0) > 0.3 : !!b?.pressed);
  private padHeld(a: string) {
    const p = this.pad; if (!p) return 0;
    const dz = (v: number) => (Math.abs(v) < 0.14 ? 0 : v);
    if (a === 'forward') return Math.max(0, -dz(p.axes[1])); if (a === 'back') return Math.max(0, dz(p.axes[1]));
    if (a === 'left') return Math.max(0, -dz(p.axes[0])); if (a === 'right') return Math.max(0, dz(p.axes[0]));
    if (a === 'up') return p.buttons[7]?.value ?? 0; if (a === 'down') return p.buttons[6]?.value ?? 0;
    if (a === 'phrase') return this.team && this.backT > 0.35 ? 1 : 0; const b = Input.PAD[a]; return b === undefined ? 0 : p.buttons[b]?.value ?? 0;
  }
  /** nur am Gamepad in diesem Bild gedrückt */ padTap(a: string) { return this.enabled && this.padPressed(a); }
  private padPressed(a: string) { if (this.team && a === 'map') return this.tap; const b = a === 'up' ? 7 : a === 'down' ? 6 : Input.PAD[a]; return !!(this.pad && b !== undefined && Input.hit(this.pad.buttons[b], b) && !this.padPrev[b]); }
  beginFrame(dt: number) {
    const p = Input.activePad(); this.pad = p; if (p && (p.buttons.some((b) => b.pressed) || p.axes.some((a) => Math.abs(a) > 0.3))) this.padUsed = performance.now();
    if (this.team) { const on = !!p?.buttons[8]?.pressed; this.tap = !on && this.backT > 0 && this.backT <= 0.35; this.backT = on ? this.backT + dt : 0; }
    if (p) { const dz = (v: number) => (Math.abs(v) < 0.12 ? 0 : v * Math.abs(v)); this.mouseDX += dz(p.axes[2]) * 1100 * dt; this.mouseDY += dz(p.axes[3]) * 900 * dt; }
  }
  /** Blickbewegung in Radiant */
  look() { if (this.still) return { x: 0, y: 0 }; const s = 0.0021 * this.sensitivity; return { x: this.mouseDX * s, y: this.mouseDY * s * (this.invertY ? -1 : 1) }; }
  endFrame() { this.pressedQ.clear(); this.pressedV.clear(); this.taken.clear(); this.mouseDX = this.mouseDY = this.wheel = 0; if (this.pad) this.padPrev = this.pad.buttons.map(Input.hit); }
}
