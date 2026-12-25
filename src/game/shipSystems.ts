import type { Game } from '../core/game';
import { clamp } from '../core/math';
/** Kleines Bordsystemmodell der Kormoran: Tanks, Strom, Kabinenluft, Triebwerkstemperaturen. Alle Anzeigen lesen von hier; nichts ist Zufall.
 *  Größenordnungen: ISS-/Orion-Unterlagen (Kabine 34 m³, 1 Person: 0,84 kg O₂/d, 1,0 kg CO₂/d, 100 W Wärme), 28-V-Gleichstromnetz mit zwei Schienen. */
export class ShipSystems {
  /** Masse Treibstoff (kg) bei vollem Tank; Mischung O₂:CH₄ = 3,6 */ readonly fullLox = 18200; readonly fullCh4 = 5055; lox = 1; ch4 = 1;
  /** Kabine: Druck bar, O₂-Partialdruck kPa, CO₂ kPa, Temperatur °C */ cabinP = 1.013; ppO2 = 21.2; co2 = 0.31; cabinT = 21.4; humidity = 45;
  /** Strom: Spannungen V, Last kW, Akku 0..1, Reaktor kW */ busA = 28.2; busB = 28.1; load = 3.4; soc = 0.97; gen = 6;
  /** je Haupttriebwerk Brennkammerdruck (bar) und Schub 0..1; Hubtriebwerke gemeinsam */ readonly chamber = [0, 0, 0]; readonly thrust = [0, 0, 0]; lift = 0; liftChamber = 0; /** Wandtemperatur der Düsen (K) */ nozzleT = 280; liftT = 280;
  /** Staupunkt-Wärmestrom (W/m²), Außenhaut (K) */ heatFlux = 0; hullT = 260;
  private bed = 0; private fan = 0; private gearLoad = 0; private last = -1;
  constructor(private g: Game) { }
  update(dt: number, power: number, receiver: boolean) {
    const s = this.g.ship, b = this.g.world.ref; if (dt <= 0) return; if (this.last < 0) { this.last = s.gear; this.hullT = this.radiative(); } const h = Math.min(dt, 0.1);
    // Tanks: gemeinsamer Füllstand, Methan läuft wegen der Regelreserve minimal nach
    this.lox = s.fuel; this.ch4 = clamp(s.fuel * 0.985 + 0.015, 0, 1) * (s.fuel > 0 ? 1 : 0);
    // Triebwerke: Turbopumpen brauchen Zeit; das mittlere führt, die äußeren folgen leicht versetzt
    for (let i = 0; i < 3; i++) { const t = this.thrust[i], want = s.thrMain, k = want > t ? 7.5 - Math.abs(i - 1) * 1.1 : 9; this.thrust[i] = t + (want - t) * (1 - Math.exp(-k * h)); if (this.thrust[i] < 0.002 && want === 0) this.thrust[i] = 0; this.chamber[i] = this.thrust[i] > 0.01 ? 18 + 100 * this.thrust[i] : this.chamber[i] * Math.exp(-6 * h); }
    this.lift = this.lift + (s.thrLift - this.lift) * (1 - Math.exp(-9 * h)); this.liftChamber = this.lift > 0.01 ? 9 + 46 * this.lift : this.liftChamber * Math.exp(-6 * h);
    const heatT = (T: number, thr: number, max: number) => { const amb = Math.max(80, Math.min(700, s.outsideTemp)), eq = thr > 0.01 ? amb + (max - amb) * Math.pow(thr, 0.35) : amb; return thr > 0.01 ? T + (eq - T) * (1 - Math.exp(-h / 2.8)) : T - (3.2e-11 * (T ** 4 - amb ** 4) + 0.004 * (T - amb)) * h; }; this.nozzleT = heatT(this.nozzleT, this.thrust[1], 1480); this.liftT = heatT(this.liftT, this.lift, 1390);
    // Außenhaut: Strahlungsgleichgewicht aus Reibung und Sonne, dünne Kacheloberfläche reagiert in Sekunden
    this.heatFlux = s.heatFlux; const eq = this.radiative(); this.hullT += (eq - this.hullT) * (1 - Math.exp(-h / (eq > this.hullT ? 1.6 : 4.5)));
    // Strom
    const gearMove = Math.abs(s.gear - this.last) > 1e-6; this.last = s.gear; this.gearLoad += ((gearMove ? 2.4 : 0) - this.gearLoad) * (1 - Math.exp(-5 * h)); const heater = clamp((255 - s.outsideTemp) / 200, 0, 1) * 0.9; this.fan = 0.35;
    const want = power < 0.03 ? 0.4 : 0.9 + 1.15 * power + this.fan + heater + (s.lights ? 1.2 : 0) + this.gearLoad + (receiver ? 0.32 : 0) + 1.9 * Math.max(this.thrust[1], this.lift) + 0.5 * Math.min(1, s.rcs.length() + s.rcsRot.length()); this.load += (want - this.load) * (1 - Math.exp(-3 * h)); const over = this.load - this.gen; this.soc = clamp(this.soc + (-over * h) / (3600 * 48), 0.05, 1); const V = 27.1 + 1.55 * this.soc; this.busA = V - this.load * 0.062 - this.gearLoad * 0.11; this.busB = V - this.load * 0.051 - (receiver ? 0.05 : 0);
    // Kabinenluft: Atmung gegen zwei Adsorberbetten im Wechsel (10 min), Regelventil auf 1013 hPa
    this.bed = (this.bed + h / 600) % 1; const scrub = 0.00118 * this.co2 * (1.25 - 0.55 * this.bed) * (power > 0.03 ? 1 : 0.1), breath = 4.0e-4 * (b.id ? 1 : 1); this.co2 = clamp(this.co2 + (breath - scrub) * h, 0.05, 6); this.ppO2 += (-4.6e-4 + clamp((21.25 - this.ppO2) * 0.05, 0, 0.01)) * h; this.cabinP += (clamp((1.0135 - this.cabinP) * 0.02, -1e-4, 4e-4) - 1.1e-8) * h;
    // Wärme: Abwärme der Geräte, Sonne durch die Scheiben, Hülle; der Radiatorkreis regelt auf 21,5 °C
    const solar = this.g.world.sunE() * 0.0011, gain = 0.0014 * this.load + solar + (this.hullT - 290) * 6e-6, cool = clamp((this.cabinT - 20.9) * 0.012, 0, 0.09); this.cabinT += (gain - cool - (this.cabinT < 20.4 ? -0.01 : 0)) * h * 0.4;
  }
  /** Gleichgewichtstemperatur der angeströmten Haut */
  private radiative() { const s = this.g.ship, E = this.g.world.sunE() * 136.1; return Math.pow((s.heatFlux * 0.9 + 0.3 * E * 0.4 + 5.67e-8 * 0.85 * Math.pow(Math.max(3, s.outsideTemp), 4) * (s.pressure > 50 ? 1 : 0.35)) / (5.67e-8 * 0.85), 0.25); }
}
