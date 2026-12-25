import { Vector3 } from 'three';
import { Game } from './core/game'; import { Flight } from './game/flight'; import { Cruise } from './game/cruise'; import { Eva } from './game/eva'; import { Footprints } from './entities/footprints'; import { Astronaut } from './entities/astronaut'; import { latLonToDir } from './core/math'; import { PLACE } from './world/places';
import { GasSystem } from './render/gas'; import { CloudSystem } from './render/clouds'; import { Plumes } from './render/plumes';
import { Interact } from './game/interact'; import { Scan } from './game/scan'; import { Receiver } from './game/receiver'; import { Logbook } from './story/logbook'; import { Story } from './story/story';
import { Machines } from './game/machines'; import { Posts } from './game/posts'; import { IceFight } from './game/ice'; import { Jolts } from './game/jolts'; import { Storm } from './game/storm';
import { Rocks } from './render/rocks';
import { Sites } from './entities/sites/index';
import { Dive } from './game/dive'; import { Guide } from './game/guide';
import { ShipView } from './entities/shipView';
import { UI } from './ui/ui'; import { keepRunning, openNet } from './crew/net/transport';
import { CloudLife } from './entities/cloudlife';
import { Sound } from './audio/director'; import { L } from './core/i18n';
async function main() {
  const canvas = document.getElementById('view') as HTMLCanvasElement, g = new Game(canvas); (window as any).__echolot = g; (window as any).V3 = Vector3;
  g.add(new Cruise(g)); g.add(new Guide(g)); /* Wegführung vor allem, was sich bewegt */ g.add(new Flight(g)); g.add(new Eva(g)); g.add(new Astronaut(g)); g.add(new Footprints(g)); g.add(new GasSystem(g)); g.add(new CloudSystem(g)); g.add(new Plumes(g)); g.add(new Rocks(g)); 
  g.add(new Sites(g)); // Schauplätze
  g.add(new CloudLife(g)); // Schwebfäden, Schweber, Böen
  g.add(new ShipView(g)); // Kormoran
  g.add(new Sound(g)); // Tonregie
  g.add(new Dive(g)); // Tauchgang unter Europas Eis; nach allen Szenensystemen, sein late() hat das letzte Wort über Licht und Bildstufen
  g.add(new Interact(g)); g.add(new Scan(g)); g.add(new Receiver(g)); g.add(new Machines(g)); g.add(new Posts(g)); g.add(new IceFight(g)); g.add(new Jolts(g)); g.add(new Storm(g)); g.add(new Logbook(g)); g.add(new Story(g)); // Handlung zuletzt
  const manual = new URLSearchParams(location.search).has('manual'), ui = g.add(new UI(g)); if (!manual) ui.menus.startBoot(); // Oberfläche nach der Handlung (Fotomodus überschreibt die Kamera)
  /* claude.ai gibt Modelle und Karten nur heraus, wer kommentieren darf (oder zur Organisation gehört): lieber gleich sagen als halb starten */ const held = (window as any).claude ? fetch(`${import.meta.env.BASE_URL}assets/astronaut/scanner.glb`).then((r) => r.ok, () => false).then((ok) => { if (!ok) throw Object.assign(new Error('scanner.glb'), { name: 'Recht' }); }) : null;
  await Promise.all([g.init((i, n, name) => ui.menus.stage(i, n, name)), held]); if (manual) g.setMode('flight'); else void ui.begin();
  Object.assign(window as any, { latLonToDir, PLACE }); if (!manual) { g.start(); keepRunning(g, () => g.crew?.handOver()); /* wirkt nur in einer Mannschaft */ void openNet(); /* sucht einen Weg zu anderen; allein folgt nichts daraus */ } (window as any).__ready = true;
}
main().catch((e) => {
  console.error(e); const ui = (window as any).__echolot?.get('ui'); if (ui) { ui.menus.fail(e); return; }
  // Ohne WebGL gibt es noch keine Oberfläche: eigene, schlichte Seite
  const box = document.createElement('div'), add = (tag: string, text: string, css: string) => { const x = document.createElement(tag); x.textContent = text; x.style.cssText = css; box.append(x); return x; }; box.setAttribute('role', 'alert'); box.style.cssText = 'position:fixed;inset:0;display:flex;flex-direction:column;justify-content:center;align-items:flex-start;gap:1.1rem;padding:0 max(2rem,12vw);background:#050608;color:#EDE6D6;font:400 1.05rem/1.5 Barlow,system-ui,sans-serif';
  add('h1', L('ECHOLOT konnte nicht starten', 'ECHOLOT could not start'), 'font-weight:300;font-size:2.6rem;line-height:1.1;margin:0'); add('p', L('Der Browser stellt keine 3D-Grafik (WebGL 2) bereit. Meist ist die Hardwarebeschleunigung ausgeschaltet: in Chrome oder Edge unter Einstellungen, System einschalten und den Browser neu starten.', 'The browser provides no 3D graphics (WebGL 2). Usually hardware acceleration is switched off: in Chrome or Edge, turn it on under Settings, System, then restart the browser.'), 'margin:0;max-width:38em');
  add('p', L('ECHOLOT braucht ein aktuelles Chrome oder Edge.', 'ECHOLOT needs an up-to-date Chrome or Edge.'), 'margin:0'); add('button', L('Neu laden', 'Reload'), 'font:inherit;color:#050608;background:#FF7A33;border:0;padding:.6rem 1.4rem;cursor:pointer').addEventListener('click', () => location.reload()); add('p', L('Meldung: ', 'Message: ') + (e instanceof Error ? e.message : String(e)), 'margin:0;opacity:.55;font-size:.85rem'); document.body.append(box);
});
