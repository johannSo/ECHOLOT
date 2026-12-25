/** Alle Stellschrauben der drei Qualitätsstufen an einer Stelle. „niedrig“ zielt auf schwache Notebooks: höchstens ~500 000 Dreiecke und rund die halbe Bildpunktlast von „mittel“. */
export type Quality = 'niedrig' | 'mittel' | 'hoch';
export interface Tier {
  /** höchste Gerätepixeldichte, Grundauflösung (Faktor je Kante), kleinster Faktor der dynamischen Auflösung */ dpr: number; scale: number; floor: number; msaa: number; /** Schärfen beim Hochrechnen */ sharp: number;
  /** Schritte der Himmelsstreuung, Teiler ihres Zwischenbilds */ sky: number; skyDiv: number;
  /** Gelände: Teilungsfaktor, zulässige Netzabweichung (Bildpunkte), dieselbe für Schatten (Faktor), feinste Bodenkörnung */ lod: number; tol: number; castTol: number; micro: boolean;
  /** Schatten: Kantenlänge der Karten, Takt der mittleren und der fernen Kaskade (Bilder), Reichweite der mittleren (Faktor) */ shadow: number; mid: number; far: number; reach: number;
  /** Geröll: Reichweite (Faktor), kleinste gezeichnete Größe und Grenzen der Netzstufen (Bildpunkte) */ rocks: number; rockMin: number; rockHi: number; rockLo: number;
}
export const TIERS: Record<Quality, Tier> = {
  niedrig: { dpr: 1, scale: 0.75, floor: 0.4, msaa: 0, sharp: 0.3, sky: 8, skyDiv: 3, lod: 1.25, tol: 4, castTol: 2, micro: false, shadow: 1024, mid: 3, far: 60, reach: 0.72, rocks: 0.6, rockMin: 2.2, rockHi: 260, rockLo: 40 },
  mittel: { dpr: 1.5, scale: 1, floor: 0.5, msaa: 2, sharp: 0.18, sky: 16, skyDiv: 2, lod: 1.8, tol: 2.2, castTol: 1, micro: true, shadow: 1536, mid: 2, far: 24, reach: 1, rocks: 1, rockMin: 1.4, rockHi: 170, rockLo: 27 },
  hoch: { dpr: 1.5, scale: 1, floor: 0.55, msaa: 4, sharp: 0.18, sky: 24, skyDiv: 2, lod: 1.8, tol: 1.3, castTol: 0.7, micro: true, shadow: 2048, mid: 2, far: 16, reach: 1, rocks: 1, rockMin: 1.4, rockHi: 170, rockLo: 27 },
};
export const tier = (s: { quality: Quality }): Tier => TIERS[s.quality] ?? TIERS.mittel;
