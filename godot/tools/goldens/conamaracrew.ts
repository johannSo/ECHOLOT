// conamaracrew.json.gz: Conamara Chaos as the browser version builds it for a crew: the further capsules with anchors, obstacles,
// seats and circles without rocks, and how each of them closes its dome.
import Conamara from '../../../src/entities/sites/conamara';
import { v3, type Context, type Instance } from './common';
import { build, describePlace, makeGame, measure } from './sitekit';

const FRAME = 1 / 30;

export default async function (c: Context, me: Instance) {
  const stage = await makeGame(me, 'conamara');
  (stage.g as any).crew = {};
  const site: any = me.run(() => new Conamara(stage.g, stage.place));
  await build(stage, site);
  c.write('conamaracrew.json.gz', me.run(() => {
    const { anchors, rocks } = describePlace(stage, site), notes: any[] = [];
    // Whoever asks for a seat needs a place that stands.
    site.ready = true;
    const seats = [0, 1, 2, 3, 4].map((i) => { const s = site.api.seat(i); return s ? { pos: v3(s.pos), look: v3(s.look) } : null; });
    const play = (what: string, seconds: number) => {
      for (let i = 1; i <= Math.round(seconds / FRAME); i++) {
        site.update(FRAME);
        if (i % 5 === 0) notes.push({ what, domes: [site.dome, ...site.row.map((o: any) => o.dome)].map((o: any) => o.rotation.x), shown: site.row.map((o: any) => o.cap.visible) });
      }
    };
    play('alone', 0.5);
    site.api.spare(2);
    site.api.openCapsule();
    play('open', 3);
    site.api.shut(2);
    play('shut 2', 1);
    site.api.shut(0);
    play('shut 0', 2);
    site.api.capsuleGone(true);
    play('gone', 1);
    site.api.capsuleGone(false);
    play('back', 2);
    site.api.openCapsule();
    play('open', 3);
    return { frame: FRAME, anchors, rocks, seats, solids: site.row.map((o: any) => measure(o.col.geometry, 0)), notes };
  }));
}
