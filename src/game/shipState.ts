import { Quaternion, Vector3 } from 'three';
/** Zustand der Kormoran. Position/Geschwindigkeit/Lage in Ref-Achsen (Doubles). */
export class ShipState {
  readonly pos = new Vector3(0, 0, 6.8e6); readonly vel = new Vector3(); readonly quat = new Quaternion(); /** Drehrate in Schiffsachsen (rad/s) */ readonly rate = new Vector3();
  fuel = 0.92; throttle = 0; /** 0 eingefahren … 1 verriegelt */ gear = 0; gearTarget = 0; lights = false; landed = false; decoupled = false; /** Schleuse 0..1 */ hatch = 0; hatchTarget = 0;
  /** Triebwerksleistung 0..1: Haupt, Hub; RCS-Impulse in Schiffsachsen */ thrMain = 0; thrLift = 0; readonly rcs = new Vector3(); readonly rcsRot = new Vector3();
  /** abgeleitete Messwerte */ alt = 0; radarAlt = 0; vSpeed = 0; hSpeed = 0; speed = 0; gLoad = 0; warp = 1; pressure = 0; outsideTemp = 3; slope = 0; warnings: string[] = []; hullHeat = 0; /** Staupunkt-Wärmestrom W/m² */ heatFlux = 0;
  /** Höhe des Ursprungs über der Fußebene (aus ship.glb), Fußpunkte in Schiffsachsen */ footY = -3; feet: Vector3[] = [new Vector3(-2.72, -3, -5.45), new Vector3(2.72, -3, -5.45), new Vector3(-3.72, -3, 5.7), new Vector3(3.72, -3, 5.7)];
}
