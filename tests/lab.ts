// Geländelabor: nur Kern, Gelände und Geröll (ohne Schiff, Figur, Oberfläche) – klein und schnell für tests/terrain_shots.mjs
import { Vector3 } from 'three';
import { Game } from '../src/core/game'; import { Rocks } from '../src/render/rocks'; import { PLACE } from '../src/world/places'; import { latLonToDir } from '../src/core/math';
const g = new Game(document.getElementById('view') as HTMLCanvasElement); Object.assign(window as any, { __echolot: g, V3: Vector3, latLonToDir, PLACE });
g.add(new Rocks(g)); g.init().catch((e) => console.error(e)).then(() => { (window as any).__ready = true; });
