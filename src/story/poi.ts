import type { Game } from '../core/game';
import { Vector3 } from 'three'; import { BODY } from '../world/bodies'; import { latLonToDir } from '../core/math'; import { L } from '../core/i18n';
/** Messziele an echten Orten, aus dem Orbit erreichbar. Koordinaten: IAU/USGS Gazetteer of Planetary Nomenclature, Landestellen: NSSDCA. [Log-Id, Körper, Name, Breite, Ost-Länge, Radius km, Reichweite km] */
const P: [string, string, string, number, number, number, number][] = [
  ['ort_apollo11', 'moon', 'Tranquility Base', 0.674, 23.473, 25, 1600], ['ort_tycho', 'moon', L('Krater Tycho', 'Tycho crater'), -43.3, 348.6, 45, 2600], ['ort_daedalus', 'moon', L('Krater Daedalus', 'Daedalus crater'), -5.9, 179.4, 48, 2600],
  ['ort_caloris', 'mercury', L('Caloris-Becken', 'Caloris Basin'), 31.5, 162.7, 700, 6000], ['ort_olympus', 'mars', 'Olympus Mons', 18.65, 226.2, 300, 5500], ['ort_valles', 'mars', 'Valles Marineris', -13.9, 300.8, 500, 5500], ['ort_jezero', 'mars', L('Krater Jezero', 'Jezero crater'), 18.4, 77.7, 45, 2400],
  ['ort_loki', 'io', 'Loki Patera', 13, 51.2, 110, 3600], ['ort_pele', 'io', L('Vulkan Pele', 'Pele volcano'), -18.7, 104.7, 150, 3600], ['ort_osiris', 'ganymede', L('Krater Osiris', 'Osiris crater'), -38, 193.6, 100, 4000], ['ort_valhalla', 'callisto', L('Valhalla-Becken', 'Valhalla Basin'), 14.7, 304, 500, 5000], ['ort_pwyll', 'europa', L('Krater Pwyll', 'Pwyll crater'), -25.2, 88.6, 40, 2600],
  ['ort_huygens', 'titan', L('Landestelle Huygens', 'Huygens landing site'), -10.6, 167.7, 60, 1500], ['ort_verona', 'miranda', 'Verona Rupes', -18.3, 347.8, 25, 900],
];
export function addPois(g: Game) {
  const scan = g.get('scan'), log = g.get('log'); if (!scan) return;
  for (const [id, body, name, lat, lon, r, range] of P) { if (log && !log.entry(id)) { console.warn('POI ohne Eintrag', id); continue; } const dir = latLonToDir(lat, lon), pos = dir.clone().multiplyScalar(BODY[body].R); scan.add({ id, label: name, log: id, radius: r * 1e3, range: range * 1e3, time: 1.8, pos: () => (g.world.ref.id === body ? pos : null), enabled: () => (g.mode === 'flight' && !g.ship.landed) }); }
  // Saturnringe: Ring B, sonnenseitig
  const ring = new Vector3(); scan.add({ id: 'ort_ringe', label: L('Saturnringe', "Saturn's rings"), log: 'ort_ringe', radius: 1.5e7, range: 9e8, time: 2, pos: () => { if (g.world.ref.id !== 'saturn') return null; ring.copy(g.view.pos).setY(0); return ring.lengthSq() < 1 ? null : ring.setLength(1.05e8); }, enabled: () => g.mode === 'flight' });
}
