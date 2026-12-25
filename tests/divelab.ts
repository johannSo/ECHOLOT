// Tauchlabor: nur Kern und Tauchszene unter Europas Eis (ohne Schiff, Figur, Handlung, Oberfläche)
import { Vector3 } from 'three';
import { Game } from '../src/core/game'; import { Dive } from '../src/game/dive'; import { Interact } from '../src/game/interact'; import { Scan } from '../src/game/scan'; import { Receiver } from '../src/game/receiver';
const g = new Game(document.getElementById('view') as HTMLCanvasElement); Object.assign(window as any, { __echolot: g, V3: Vector3 });
g.add(new Dive(g)); g.add(new Interact(g)); g.add(new Scan(g)); g.add(new Receiver(g)); g.setRef('europa'); g.init().catch((e) => console.error(e)).then(() => { g.setMode('cinematic'); (window as any).__ready = true; });
