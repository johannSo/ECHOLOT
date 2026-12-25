import { L } from '../core/i18n';
/** Physikalische Daten der Himmelskörper. Quellen: NASA/JPL SSD (Planetary Physical Parameters, Satellite Mean Elements), IAU WGCCRE 2015, NSSDCA Fact Sheets. */
export interface AtmoParams {
  /** Höhe der Oberkante (m) */ top: number;
  /** Rayleigh-Streuung (1/m) bei RGB am Boden (Bezugsradius), Skalenhöhe */ rayleigh: [number, number, number]; hR: number;
  /** Mie/Aerosol: Streuung, Absorption (1/m), Skalenhöhe, Asymmetrie */ mie: [number, number, number]; mieAbs: [number, number, number]; hM: number; g: number;
  /** absorbierende Schicht (Ozon/Methan): Koeffizient, Mitte, Breite */ abs: [number, number, number]; absC: number; absW: number;
  /** Bodenalbedo für Mehrfachstreuung */ ground: [number, number, number];
  /** Oberflächendruck Pa, Temperatur K */ p0: number; t0: number; /** Höhe (m), ab der die Streuprofile beginnen (Venus: Wolkenoberkante) */ base?: number;
}
export type BodyKind = 'star' | 'rocky' | 'gas' | 'cloudy';
export interface BodyDef {
  id: string; name: string; parent: string | null; kind: BodyKind;
  R: number; flat: number; mu: number; g: number;
  /** Bahn: a in m, e, i, Ω, ω̄ (Länge des Perihels), L (mittlere Länge) in Grad, Raten pro Jahrhundert (Planeten) bzw. n in Grad/Tag (Monde) */
  orbit?: { a: number; e: number; i: number; node: number; peri: number; L: number; n: number; da?: number; de?: number; di?: number; dnode?: number; dperi?: number; plane?: 'ecliptic' | 'equator' };
  /** Rotation: Pol RA/Dec (J2000, Grad), W0, Wd (Grad/Tag). locked = gebunden an Elternkörper */
  pole?: [number, number]; W0?: number; Wd?: number; locked?: boolean;
  albedo: [number, number, number]; geoAlbedo: number;
  tempK: number; landable: boolean; atmo?: AtmoParams;
  /** Gelände-Stil der prozeduralen Feinstruktur */ style?: 'moon' | 'mercury' | 'mars' | 'io' | 'europa' | 'ganymede' | 'callisto' | 'titan' | 'enceladus' | 'miranda' | 'triton' | 'ice';
  rings?: { inner: number; outer: number };
  major: boolean;
}
export const AU = 1.495978707e11;
const P = (a: number, da: number, e: number, de: number, i: number, di: number, L: number, dL: number, peri: number, dperi: number, node: number, dnode: number) =>
  ({ a: a * AU, da: da * AU, e, de, i, di, L, n: dL / 36525, peri, dperi, node, dnode, plane: 'ecliptic' as const });
const M = (akm: number, e: number, i: number, periodDays: number, L: number, node = 0, peri = 0, plane: 'ecliptic' | 'equator' = 'equator') =>
  ({ a: akm * 1e3, e, i, node, peri, L, n: 360 / periodDays, plane });
const G = 6.6743e-11;
type B = Partial<BodyDef> & Pick<BodyDef, 'id' | 'name' | 'parent' | 'kind' | 'R' | 'mu' | 'albedo' | 'tempK'>;
const mk = (b: B): BodyDef => ({ flat: 0, g: b.mu / (b.R * b.R), geoAlbedo: 0.3, landable: false, major: false, ...b } as BodyDef);
const k3 = (km3: number) => km3 * 1e9;

export const BODIES: BodyDef[] = [
  mk({ id: 'sun', name: L('Sonne', 'Sun'), parent: null, kind: 'star', R: 6.957e8, mu: 1.32712440018e20, albedo: [1, 1, 1], tempK: 5772, pole: [286.13, 63.87], W0: 84.176, Wd: 14.1844, major: true }),
  mk({ id: 'mercury', name: L('Merkur', 'Mercury'), parent: 'sun', kind: 'rocky', R: 2.4397e6, mu: k3(22031.87), albedo: [0.105, 0.098, 0.09], geoAlbedo: 0.142, tempK: 440, landable: true, style: 'mercury', major: true,
    orbit: P(0.38709927, 3.7e-7, 0.20563593, 1.906e-5, 7.00497902, -0.00594749, 252.2503235, 149472.67411175, 77.45779628, 0.16047689, 48.33076593, -0.12534081), pole: [281.0103, 61.4155], W0: 329.5988, Wd: 6.1385108 }),
  mk({ id: 'venus', name: 'Venus', parent: 'sun', kind: 'cloudy', R: 6.0518e6, mu: k3(324858.59), albedo: [0.86, 0.80, 0.66], geoAlbedo: 0.689, tempK: 737, major: true,
    orbit: P(0.72333566, 3.9e-6, 0.00677672, -4.107e-5, 3.39467605, -7.889e-4, 181.9790995, 58517.81538729, 131.60246718, 0.00268329, 76.67984255, -0.27769418), pole: [272.76, 67.16], W0: 160.2, Wd: -1.4813688,
    atmo: { base: 66e3, top: 1.15e5, rayleigh: [0, 0, 0], hR: 10700, mie: [1.5e-5, 1.5e-5, 1.45e-5], mieAbs: [0, 0, 2e-7], hM: 4.6e3, g: 0.72, abs: [0, 0, 0], absC: 0, absW: 1, ground: [0.8, 0.74, 0.6], p0: 9.2e6, t0: 737 } }),
  mk({ id: 'earth', name: L('Erde', 'Earth'), parent: 'sun', kind: 'cloudy', R: 6.371e6, flat: 0.00335, mu: k3(398600.44), albedo: [0.28, 0.32, 0.4], geoAlbedo: 0.434, tempK: 288, major: true,
    orbit: P(1.00000261, 5.62e-6, 0.01671123, -4.392e-5, -1.531e-5, -0.01294668, 100.46457166, 35999.37244981, 102.93768193, 0.32327364, 0, 0), pole: [0, 90], W0: 190.147, Wd: 360.9856235,
    atmo: { top: 1.0e5, rayleigh: [4.9e-6, 11.4e-6, 27.6e-6], hR: 8000, mie: [3.996e-6, 3.996e-6, 3.996e-6], mieAbs: [4.4e-7, 4.4e-7, 4.4e-7], hM: 1200, g: 0.8, abs: [0.55e-6, 1.3e-6, 0.085e-6], absC: 25e3, absW: 15e3, ground: [0.1, 0.12, 0.15], p0: 101325, t0: 288 } }),
  mk({ id: 'mars', name: 'Mars', parent: 'sun', kind: 'rocky', R: 3.3895e6, flat: 0.00589, mu: k3(42828.37), albedo: [0.32, 0.19, 0.11], geoAlbedo: 0.17, tempK: 210, landable: true, style: 'mars', major: true,
    orbit: P(1.52371034, 1.847e-5, 0.0933941, 7.882e-5, 1.84969142, -0.00813131, -4.55343205, 19140.30268499, -23.94362959, 0.44441088, 49.55953891, -0.29257343), pole: [317.681, 52.887], W0: 176.63, Wd: 350.89198226,
    // Staub: streut Rot stärker und absorbiert Blau -> butterscotch-Himmel, blauer Sonnenuntergang (Vorwärtsstreuung)
    atmo: { top: 9e4, rayleigh: [1.9e-7, 4.4e-7, 1.08e-6], hR: 11100, mie: [3.1e-5, 2.75e-5, 2.1e-5], mieAbs: [1.2e-6, 4.2e-6, 1.05e-5], hM: 11000, g: 0.72, abs: [0, 0, 0], absC: 0, absW: 1, ground: [0.32, 0.19, 0.11], p0: 636, t0: 210 } }),
  mk({ id: 'jupiter', name: 'Jupiter', parent: 'sun', kind: 'gas', R: 6.9911e7, flat: 0.06487, mu: k3(126712764.1), albedo: [0.62, 0.54, 0.44], geoAlbedo: 0.538, tempK: 165, major: true,
    orbit: P(5.202887, -1.1607e-4, 0.04838624, -1.3253e-4, 1.30439695, -0.00183714, 34.39644051, 3034.74612775, 14.72847983, 0.21252668, 100.47390909, 0.20469106), pole: [268.057, 64.495], W0: 284.95, Wd: 870.536,
    atmo: { top: 3e5, rayleigh: [7e-7, 1.55e-6, 3.6e-6], hR: 27000, mie: [1.4e-6, 1.3e-6, 1.1e-6], mieAbs: [0, 1e-7, 4e-7], hM: 22000, g: 0.7, abs: [0, 0, 0], absC: 0, absW: 1, ground: [0.6, 0.52, 0.42], p0: 1e5, t0: 165 } }),
  mk({ id: 'saturn', name: 'Saturn', parent: 'sun', kind: 'gas', R: 5.8232e7, flat: 0.09796, mu: k3(37940584.8), albedo: [0.68, 0.58, 0.42], geoAlbedo: 0.499, tempK: 134, major: true, rings: { inner: 7.4658e7, outer: 1.4022e8 },
    orbit: P(9.53667594, -0.0012506, 0.05386179, -5.0991e-4, 2.48599187, 0.00193609, 49.95424423, 1222.49362201, 92.59887831, -0.41897216, 113.66242448, -0.28867794), pole: [40.589, 83.537], W0: 38.9, Wd: 810.7939024,
    atmo: { top: 6e5, rayleigh: [5e-7, 1.15e-6, 2.7e-6], hR: 59500, mie: [1.2e-6, 1.05e-6, 7.5e-7], mieAbs: [0, 1e-7, 4e-7], hM: 45000, g: 0.68, abs: [0, 0, 0], absC: 0, absW: 1, ground: [0.66, 0.56, 0.4], p0: 1e5, t0: 134 } }),
  mk({ id: 'uranus', name: 'Uranus', parent: 'sun', kind: 'gas', R: 2.5362e7, flat: 0.02293, mu: k3(5794556.4), albedo: [0.45, 0.62, 0.66], geoAlbedo: 0.488, tempK: 76, major: true, rings: { inner: 3.8e7, outer: 5.12e7 },
    orbit: P(19.18916464, -0.00196176, 0.04725744, -4.397e-5, 0.77263783, -0.00242939, 313.23810451, 428.48202785, 170.9542763, 0.40805281, 74.01692503, 0.04240589), pole: [257.311, -15.175], W0: 203.81, Wd: -501.1600928,
    atmo: { top: 3e5, rayleigh: [6e-7, 1.4e-6, 3.3e-6], hR: 27700, mie: [5e-7, 6e-7, 6e-7], mieAbs: [5e-7, 5e-8, 0], hM: 24000, g: 0.65, abs: [0, 0, 0], absC: 0, absW: 1, ground: [0.45, 0.62, 0.66], p0: 1e5, t0: 76 } }),
  mk({ id: 'neptune', name: L('Neptun', 'Neptune'), parent: 'sun', kind: 'gas', R: 2.4622e7, flat: 0.01708, mu: k3(6836527.1), albedo: [0.38, 0.56, 0.68], geoAlbedo: 0.442, tempK: 72, major: true,
    orbit: P(30.06992276, 2.6291e-4, 0.00859048, 5.105e-5, 1.77004347, 3.5372e-4, -55.12002969, 218.45945325, 44.96476227, -0.32241464, 131.78422574, -0.00508664), pole: [299.36, 43.46], W0: 249.978, Wd: 541.1397757,
    atmo: { top: 2.5e5, rayleigh: [6e-7, 1.4e-6, 3.5e-6], hR: 20000, mie: [4e-7, 5e-7, 5.5e-7], mieAbs: [6e-7, 6e-8, 0], hM: 18000, g: 0.65, abs: [0, 0, 0], absC: 0, absW: 1, ground: [0.38, 0.56, 0.68], p0: 1e5, t0: 72 } }),
  // --- Monde ---
  mk({ id: 'moon', name: L('Mond', 'Moon'), parent: 'earth', kind: 'rocky', R: 1.7374e6, mu: k3(4902.8), albedo: [0.128, 0.12, 0.108], geoAlbedo: 0.12, tempK: 250, landable: true, style: 'moon', major: true, locked: true, orbit: M(384400, 0.0554, 5.16, 27.321582, 218.316, 125.08, 83.353, 'ecliptic') }),
  mk({ id: 'phobos', name: 'Phobos', parent: 'mars', kind: 'rocky', R: 1.108e4, mu: k3(7.1e-4), albedo: [0.07, 0.065, 0.06], geoAlbedo: 0.071, tempK: 233, locked: true, orbit: M(9376, 0.0151, 1.075, 0.319, 92) }),
  mk({ id: 'deimos', name: 'Deimos', parent: 'mars', kind: 'rocky', R: 6.2e3, mu: k3(9.6e-5), albedo: [0.075, 0.07, 0.062], geoAlbedo: 0.068, tempK: 233, locked: true, orbit: M(23458, 0.0002, 1.79, 1.263, 296) }),
  mk({ id: 'io', name: 'Io', parent: 'jupiter', kind: 'rocky', R: 1.8216e6, mu: k3(5959.9), albedo: [0.7, 0.62, 0.38], geoAlbedo: 0.63, tempK: 110, landable: true, style: 'io', major: true, locked: true, orbit: M(421800, 0.0041, 0.036, 1.769138, 106.077) }),
  mk({ id: 'europa', name: 'Europa', parent: 'jupiter', kind: 'rocky', R: 1.5608e6, mu: k3(3202.7), albedo: [0.68, 0.64, 0.57], geoAlbedo: 0.67, tempK: 102, landable: true, style: 'europa', major: true, locked: true, orbit: M(671100, 0.0094, 0.466, 3.551181, 175.7) }),
  mk({ id: 'ganymede', name: L('Ganymed', 'Ganymede'), parent: 'jupiter', kind: 'rocky', R: 2.6312e6, mu: k3(9887.8), albedo: [0.44, 0.41, 0.36], geoAlbedo: 0.43, tempK: 110, landable: true, style: 'ganymede', major: true, locked: true, orbit: M(1070400, 0.0013, 0.177, 7.154553, 120.6) }),
  mk({ id: 'callisto', name: L('Kallisto', 'Callisto'), parent: 'jupiter', kind: 'rocky', R: 2.4103e6, mu: k3(7179.3), albedo: [0.2, 0.185, 0.16], geoAlbedo: 0.17, tempK: 134, landable: true, style: 'callisto', major: true, locked: true, orbit: M(1882700, 0.0074, 0.192, 16.689017, 84.4) }),
  mk({ id: 'mimas', name: 'Mimas', parent: 'saturn', kind: 'rocky', R: 1.982e5, mu: k3(2.503), albedo: [0.6, 0.6, 0.58], geoAlbedo: 0.96, tempK: 64, locked: true, orbit: M(185540, 0.0196, 1.574, 0.942422, 128) }),
  mk({ id: 'enceladus', name: 'Enceladus', parent: 'saturn', kind: 'rocky', R: 2.521e5, mu: k3(7.21), albedo: [0.88, 0.9, 0.92], geoAlbedo: 1.37, tempK: 75, landable: true, style: 'enceladus', major: true, locked: true, orbit: M(238040, 0.0047, 0.009, 1.370218, 40) }),
  mk({ id: 'tethys', name: 'Tethys', parent: 'saturn', kind: 'rocky', R: 5.311e5, mu: k3(41.21), albedo: [0.75, 0.75, 0.73], geoAlbedo: 1.2, tempK: 86, locked: true, orbit: M(294670, 0.0001, 1.091, 1.887802, 250) }),
  mk({ id: 'dione', name: 'Dione', parent: 'saturn', kind: 'rocky', R: 5.614e5, mu: k3(73.11), albedo: [0.65, 0.65, 0.63], geoAlbedo: 0.998, tempK: 87, locked: true, orbit: M(377420, 0.0022, 0.028, 2.736916, 320) }),
  mk({ id: 'rhea', name: 'Rhea', parent: 'saturn', kind: 'rocky', R: 7.635e5, mu: k3(153.94), albedo: [0.62, 0.61, 0.59], geoAlbedo: 0.949, tempK: 76, locked: true, orbit: M(527070, 0.001, 0.333, 4.517503, 15) }),
  mk({ id: 'titan', name: 'Titan', parent: 'saturn', kind: 'rocky', R: 2.57473e6, mu: k3(8978.14), albedo: [0.3, 0.2, 0.09], geoAlbedo: 0.22, tempK: 94, landable: true, style: 'titan', major: true, locked: true, orbit: M(1221870, 0.0288, 0.306, 15.945448, 190),
    atmo: { top: 6e5, rayleigh: [5e-7, 1.2e-6, 2.9e-6], hR: 21000, mie: [9.5e-6, 7.6e-6, 4.6e-6], mieAbs: [3e-7, 2.2e-6, 6.6e-6], hM: 62000, g: 0.62, abs: [0, 1.5e-7, 9e-7], absC: 420e3, absW: 90e3, ground: [0.2, 0.13, 0.06], p0: 146700, t0: 94 } }),
  mk({ id: 'iapetus', name: 'Iapetus', parent: 'saturn', kind: 'rocky', R: 7.343e5, mu: k3(120.52), albedo: [0.35, 0.32, 0.27], geoAlbedo: 0.6, tempK: 110, locked: true, orbit: M(3560840, 0.0293, 8.298, 79.3215, 70) }),
  mk({ id: 'miranda', name: 'Miranda', parent: 'uranus', kind: 'rocky', R: 2.358e5, mu: k3(4.3), albedo: [0.33, 0.33, 0.33], geoAlbedo: 0.32, tempK: 60, landable: true, style: 'miranda', major: true, locked: true, orbit: M(129900, 0.0013, 4.338, 1.413, 210) }),
  mk({ id: 'ariel', name: 'Ariel', parent: 'uranus', kind: 'rocky', R: 5.789e5, mu: k3(83.5), albedo: [0.42, 0.41, 0.4], geoAlbedo: 0.53, tempK: 60, locked: true, orbit: M(190900, 0.0012, 0.041, 2.52, 60) }),
  mk({ id: 'umbriel', name: 'Umbriel', parent: 'uranus', kind: 'rocky', R: 5.847e5, mu: k3(85.1), albedo: [0.2, 0.2, 0.2], geoAlbedo: 0.26, tempK: 75, locked: true, orbit: M(266000, 0.0039, 0.128, 4.144, 130) }),
  mk({ id: 'titania', name: 'Titania', parent: 'uranus', kind: 'rocky', R: 7.889e5, mu: k3(226.9), albedo: [0.3, 0.29, 0.28], geoAlbedo: 0.35, tempK: 70, locked: true, orbit: M(436300, 0.0011, 0.079, 8.706, 280) }),
  mk({ id: 'oberon', name: 'Oberon', parent: 'uranus', kind: 'rocky', R: 7.614e5, mu: k3(205.3), albedo: [0.26, 0.25, 0.23], geoAlbedo: 0.31, tempK: 75, locked: true, orbit: M(583500, 0.0014, 0.068, 13.463, 30) }),
  mk({ id: 'triton', name: 'Triton', parent: 'neptune', kind: 'rocky', R: 1.3534e6, mu: k3(1428.5), albedo: [0.72, 0.66, 0.6], geoAlbedo: 0.76, tempK: 38, landable: true, style: 'triton', major: true, locked: true, orbit: M(354759, 0.000016, 156.865, 5.876854, 264),
    atmo: { top: 6e4, rayleigh: [2.0e-10, 4.7e-10, 1.15e-9], hR: 14500, mie: [3.2e-8, 3.4e-8, 3.8e-8], mieAbs: [0, 0, 0], hM: 9000, g: 0.7, abs: [0, 0, 0], absC: 0, absW: 1, ground: [0.7, 0.65, 0.6], p0: 1.4, t0: 38 } }),
  mk({ id: 'ceres', name: 'Ceres', parent: 'sun', kind: 'rocky', R: 4.697e5, mu: k3(62.63), albedo: [0.09, 0.088, 0.085], geoAlbedo: 0.09, tempK: 168, orbit: { a: 2.767 * AU, e: 0.0785, i: 10.59, node: 80.3, peri: 153.9, L: 160, n: 0.21408, plane: 'ecliptic' }, pole: [291.4, 66.76], W0: 170.65, Wd: 952.1532 }),
  mk({ id: 'pluto', name: 'Pluto', parent: 'sun', kind: 'rocky', R: 1.1883e6, mu: k3(869.6), albedo: [0.55, 0.48, 0.4], geoAlbedo: 0.52, tempK: 44, orbit: { a: 39.482 * AU, e: 0.2488, i: 17.14, node: 110.3, peri: 224.07, L: 238.93, n: 0.003964, plane: 'ecliptic' }, pole: [132.993, -6.163], W0: 302.695, Wd: 56.3625225 }),
  mk({ id: 'charon', name: 'Charon', parent: 'pluto', kind: 'rocky', R: 6.06e5, mu: k3(105.9), albedo: [0.36, 0.35, 0.34], geoAlbedo: 0.37, tempK: 53, locked: true, orbit: M(19591, 0.0002, 0.08, 6.3872, 100) }),
];
export const BODY: Record<string, BodyDef> = Object.fromEntries(BODIES.map((b) => [b.id, b]));
void G;
