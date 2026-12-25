import type { AudioEngine, PlayOpts } from './AudioEngine';
import { BAR } from './AudioEngine';
import { sync, beatPhase, sounds } from '../entities/creatures/rhythm';
/**
 * Der Herzschlag als Instrument. Lub–Dub wie die Aufnahme aus dem Bauch der Mutter: warm, tief, ohne Höhen. Jede Welt fügt eine Stimme hinzu
 * (Zeiten wie VOICES in rhythm.ts und wie in der Musik). Geplant wird im Voraus auf dem Taktraster, das auch die Musik trägt.
 */
const PARTS: { id: string; at: number; gain: number; from: number; pan: number }[] = [
  { id: 'pulse_lub', at: 0, gain: 1, from: 1, pan: 0 }, { id: 'pulse_dub', at: 0.4, gain: 0.8, from: 1, pan: 0 },
  { id: 'pulse_third', at: 1.6, gain: 0.75, from: 2, pan: 0.18 }, { id: 'pulse_deep', at: 2.0, gain: 0.8, from: 3, pan: -0.12 }, { id: 'pulse_fourth', at: 1.0, gain: 0.6, from: 4, pan: -0.3 }, { id: 'pulse_choir', at: 0.2, gain: 0.75, from: 5, pan: 0 },
];
/** Körper der Umgebung: Klangfarbe über dem Schlag, solange man dort zuhört. [Klang, Zeit, Pegel] */
const COLOR: Record<string, [string, number, number]> = { jupiter: ['pulse_breath', 0.06, 0.6], europa: ['pulse_sing', 0.02, 0.5], triton: ['pulse_choir', 1.2, 0.3] };
/** weiter als das: hart setzen, wenn gerade nichts zu hören ist */ const SNAP = 0.08;

export class Heart {
  /** eigener Pegel der Regie (z. B. leiser Schlag unter Johannas Stimme), unabhängig vom Horcher */ solo = 0; soloVoices = 1; /** gesperrt: völlige Stille */ mute = false; private planned = -1; private o: PlayOpts = {};
  constructor(private e: AudioEngine) { }
  /** sichtbaren Schlag (Spielzeit) weich auf das Taktraster ziehen; höchstens 15 % schneller oder langsamer */
  lock(time: number, dt: number, audible: boolean) {
    const e = this.e; if (!e.running) { sync.loose += (1 - sync.loose) * Math.min(1, dt); return; } if (dt <= 0) return; sync.loose += (0.35 - sync.loose) * Math.min(1, dt); let d = e.beat / BAR - beatPhase(time); d -= Math.round(d); d *= BAR;
    if (!audible && Math.abs(d) > SNAP) sync.shift += d; else sync.shift += Math.max(-0.15 * dt, Math.min(0.15 * dt, d * Math.min(1, dt * 2)));
  }
  /** einmal je Bild: nächsten Takt planen, sobald er weniger als 0,14 s entfernt ist */
  update(level: number, voices: number, place: string) {
    const e = this.e; if (!e.running || this.mute) return; const l = Math.max(level, this.solo); if (l < 0.03) return; const at = e.nextBar(0.004), k = Math.round((at - e.epoch) / BAR); if (k === this.planned || at - e.now > 0.14) return; this.beat(k, at, level >= this.solo ? voices : Math.max(this.soloVoices, 1), l, level > 0.04 ? place : '');
  }
  private beat(k: number, at: number, voices: number, level: number, place: string) {
    this.planned = k; const g = Math.pow(level, 0.8), o = this.o; for (const p of PARTS) { if (!sounds(voices, p.from)) continue; o.at = at + p.at; o.gain = p.gain * g; o.pan = p.pan; /* schlechter Empfang: dumpf */ o.lowpass = 260 + 5200 * level * level; o.bus = 'signal'; this.e.play(p.id, o); }
    const c = COLOR[place]; if (c) { o.at = at + c[1]; o.gain = c[2] * g; o.pan = 0; this.e.play(c[0], o); }
  }
  /** Aufruf von außen (Horcher, Schauplätze): trägt nur bei, wenn der Takt nicht ohnehin geplant ist */
  pulse(voices: number, level: number) { const e = this.e; if (!e.running || this.mute) return; const near = Math.round((e.now - e.epoch) / BAR); if (near === this.planned) return; const at = e.epoch + near * BAR; this.beat(near, Math.max(at, e.now + 0.005), voices, level, ''); }
}
