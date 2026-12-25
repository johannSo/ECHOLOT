import type { Story } from '../story'; import type { CrewCtx } from './ctx'; import type { Crew, Run } from '../../crew/types'; import { inText } from '../ctx'; import { BODIES, BODY } from '../../world/bodies'; import { PLACE, PLACES } from '../../world/places'; import { SCANS } from './scans'; import { FREE_POSTS, goodPost } from './posts'; import { L } from '../../core/i18n';
/** nebenbei Vermessenes */ const FREE = SCANS.filter((i) => /^(body|ort)_/.test(i));
/** Was die Handlung zu mehreren nebenher regelt (docs/CREW.md 3.5, 5.4, 7.3): Schritt halten mit dem Host, Unfall aus Sicht der anderen, Startzählung, Kurswünsche, Abstimmung im Reiseflug. Gibt es nur, wenn g.crew gesetzt ist */
export class Bord {
  /** zuletzt betretene Etappe (crew.at.run), −1 = noch keine */ run = -1; /** wartet gerade am Tor auf den Host */ gating = false; private late = 0; private wasDown = false; private fromStart = 1e9; private said = -1e9; private counting = false; private told = -1e9; private shown: number | null = null; private fetch = 0; private empty = 0; private offered = false; private wishes = new Map<number, string>(); private navT = 0; private navKey = ''; private ballot = -1;
  /** eigene Messungen, die noch nicht alle haben: wie lange der Host sie schon kennt */ private finds = new Map<string, number>(); private findT = 0; private aged = new Map<string, number>();
  constructor(readonly s: Story) { s.g.events.on('scanned', (p: any) => { if (s.g.crew && FREE.includes(p?.id)) this.finds.set(p.id, 0); }); s.g.events.on('post', (p: any) => { if (s.g.crew && s.done && !this.applying && FREE_POSTS.includes(p?.id) && (p.kind === 'placed' || p.kind === 'taken')) this.posts.set(p.id, { up: p.kind === 'placed', t: 0 }); }); }
  private get g() { return this.s.g; }
  /** Der Pilot hat das Schiff verloren: Warten in den Etappen steht still, bis er wieder fliegt */
  get down(): boolean { const C = this.g.crew!; return C.at.rescue || (!C.pilot && !!C.feed('u')?.crashed); }
  update(dt: number) {
    const C = this.g.crew!; this.g.input.team = true; if (dt <= 0) return; this.drift(dt, C); this.crash(C); this.launch(dt, C); this.course(dt, C); this.cruise(C); this.seat(dt, C); this.stall(dt, C); this.share(dt, C); this.build(dt, C);
  }
  /** Der Host ist weiter (oder woanders): nach 4 s hinterher */
  private drift(dt: number, C: Crew) { const off = !C.host && !this.gating && this.run >= 0 && C.at.run !== this.run && !this.down; this.late = off ? this.late + dt * (this.s.radio.current ? 0.25 : 1) /* ein eigener Zuruf hat die Zeile der Handlung verzögert: ausreden lassen statt schwarz zu blenden */ : 0; if (this.late > 4) { this.late = 0; this.s.follow(); } }
  /** Blende und Funkspruch für alle, die nicht am Steuer saßen */
  private crash(C: Crew) { const d = this.down || this.s.recovering; if (d !== this.wasDown) { this.wasDown = d; if (d && this.down && !this.s.recovering) { this.s.cue('crash'); this.g.pipeline.hurt = 1; void this.s.fade(0, 0.35); this.fromStart = 0; } else if (!d && this.fromStart < 1e9) { this.fromStart = 1e9; this.g.pipeline.hurt = 0; void this.s.fade(1, 1.2); if (C.host) this.s.radio.shout('bark_crash'); } } }

  /** Himmelskörper und Orte, die einer nebenbei vermisst, kennen alle. Der Host nimmt den Schlüssel nach 12 s zurück, damit die Liste nicht wächst */
  private share(dt: number, C: Crew) {
    if (C.fast || this.gating || this.run < 0 || (this.findT += dt) < 0.4) return; const t = this.findT; this.findT = 0; const sc = this.g.get('scan'), log = this.g.get('log'); if (!sc) return; let n = 0;
    for (const id of FREE) { const k = 'fund_' + SCANS.indexOf(id), r = C.rec(k), own = this.finds.get(id); if (!r) { if (own !== undefined && n++ < 2) { if (own > 8) { this.finds.delete(id); C.unclaim(k); } else C.claim(k); } if (C.host) { const m = C.met(k); if (m) C.settle(k, m); } this.aged.delete(k); continue; }
      if (own !== undefined) { this.finds.set(id, own + t); if (own > 5) { this.finds.delete(id); C.unclaim(k); } } if (!sc.done.has(id)) { sc.done.add(id); log?.unlock(id); } const a = (this.aged.get(k) ?? 0) + t; this.aged.set(k, a); if (C.host && a > 12 && !C.claims(k).length) C.revoke(k); }
  }

  /** Horchposten im freien Erkunden: Wer einen aufstellt oder abbaut, meldet es, der Host prüft und entscheidet, alle übernehmen es. Auch dieser Schlüssel geht nach 12 s wieder weg; danach steht es in der Zustandskarte */
  private posts = new Map<string, { up: boolean; t: number }>(); private applying = false; private took = new Map<string, string>(); private agedP = new Map<string, number>(); private postT = 0;
  private build(dt: number, C: Crew) {
    if (!this.s.done || this.gating || C.fast || (this.postT += dt) < 0.4) return; const t = this.postT; this.postT = 0; const g = this.g, P = g.get('posts'), F = (this.s.flags.posts ??= {}); if (!P) return; let n = 0;
    for (const id of FREE_POSTS) for (const up of [true, false]) {
      const k = (up ? 'post_' : 'nimm_') + id, other = (up ? 'nimm_' : 'post_') + id, own = this.posts.get(id), mine = own?.up === up ? own : null, ok = (v: number[]) => (up ? goodPost(v, id, g.world.ref.id === id && g.ship.landed ? g.ship.pos : undefined, 20000) : !v.length); C.guard(k, ok); if (!mine) C.unclaim(k);
      let r = C.rec(k); if (!r) { this.took.delete(k); this.agedP.delete(k); const p = F[id]; if (mine) { if (mine.t > 8 || (up && p?.lat === undefined)) { this.posts.delete(id); C.unclaim(k); } else if (n++ < 4) C.claim(k, up ? [p.lat, p.lon, p.h ?? 0, p.y ?? 0] : []); }
        if (C.host) { const s = C.claims(k).find((x) => ok(C.said(k, x) ?? [])); if (s !== undefined) { C.revoke(other); C.settle(k, { slot: s, v: C.said(k, s)! }); r = C.rec(k); } } if (!r) continue; }
      if (mine) { this.posts.delete(id); C.unclaim(k); } const w = `${r.slot}|${r.v}`; if (this.took.get(k) !== w) { this.took.set(k, w); if (up ? ok(r.v) : true) this.apply(id, up ? r.v : null, r.slot === C.me); } const a = (this.agedP.get(k) ?? 0) + t; this.agedP.set(k, a); if (C.host && a > 12 && !C.claims(k).length) C.revoke(k);
    }
  }
  private apply(id: string, v: number[] | null, mine: boolean) {
    const g = this.g, P = g.get('posts'), F = this.s.flags.posts ??= {}, p = F[id]; if (v ? mine && P.has(id) : !p) return; if (v && p && Math.abs((p.lat ?? 999) - v[0]) < 1e-6 && Math.abs((p.lon ?? 999) - v[1]) < 1e-6) return;
    this.applying = true; try { if (P.placing?.id === id) P.placing.cancel(); if (p) P.take(id); if (v) { F[id] = { body: id, lat: v[0], lon: v[1], h: v[2], k: 'posten', ...(v[3] ? { y: v[3] } : null) }; g.events.emit('post', { id, kind: 'placed', pos: P.at(id)?.clone() ?? null }); this.s.autosave(); } } finally { this.applying = false; }
  }

  // ---------- Startzählung ----------
  /** Aktive, die noch draußen stehen */ private outside(C: Crew) { return C.active.filter((m) => m.body && !m.body.dive); }
  private launch(dt: number, C: Crew) {
    const g = this.g, i = g.input, s = g.ship, e = g.get('eva'), out = this.outside(C), aboard = g.mode === 'flight' && !e?.active, deep = C.active.some((m) => m.body?.dive), wait = C.pilot && aboard && s.landed && !deep && out.length > 0;
    /* Solange jemand taucht, bleibt das Schiff stehen: Er käme sonst nicht mehr an Bord */ if (C.pilot && aboard && s.landed && deep) { i.mute.add('up'); if (i.raw('up') > 0.1 && !g.get('flight')?.locked && g.time - this.told > 6) { this.told = g.time; g.get('ui')?.notify?.(L('Erst müssen alle an Bord sein.', 'Everyone has to be on board first.')); } }
    /* Abheben erst, wenn alle da sind: LEER beginnt die Zählung */
    else if (wait) { i.mute.add('up'); if (!this.counting && !g.get('ui')?.menuOpen && !g.get('flight')?.locked && i.raw('up') > 0.1) { this.counting = true; C.signal('launch', 1); } } else if (i.mute.delete('up') && this.counting && C.pilot && aboard && s.landed) g.get('flight')?.liftOff?.();
    if (this.counting && !wait) { this.counting = false; C.signal('launch', null); }
    if (C.host) { const at = C.at as Run, p = C.members.find((m) => m.station === 'pilot' && !m.lost), ask = !!p && C.signals('launch').has(p.slot); if (at.launch === null && ask && s.landed && out.length) { at.launch = C.now() + 10; if (g.time - this.said > 400) { this.said = g.time; this.s.radio.shout('bark_c_launch'); } } else if (at.launch !== null && (!out.length || !s.landed || (!ask && C.now() < at.launch - 1))) at.launch = null; }
    const t = C.at.launch, left = t === null ? null : t - C.now(), sec = left === null ? null : Math.max(0, Math.ceil(left)); if (sec !== this.shown) { this.shown = sec; C.ui.count(sec); }
    if (left !== null && left < 5) { const M = g.get('machines'); if (M) for (const [id, m] of M.list) if (m.awake && !m.off && C.brawl.owns(id)) M.sleep(id); }
    /* wer noch draußen ist, sitzt gleich drinnen; ebenso, wenn das Schiff ohne ihn abhebt */ this.fetch -= dt; const gone = !s.landed && s.alt > 3 && !!C.feed('u'); if (e?.active && g.mode === 'eva' && !e.busy && this.fetch <= 0 && ((left !== null && left <= 0) || gone)) { this.fetch = 1; void e.enter(); }
  }
  /** Die Handlung wartet auf das Schiff, und es kommt dem Ziel nicht näher: s. Nach 75 s bietet LOT reihum einem anderen das Steuer an; ab 90 s heißt Schweigen des Piloten Ja (seats.ts) */ stuck = 0; private best = 1e99; private kind = ''; private asked = -1;
  private stall(dt: number, C: Crew) {
    const g = this.g, st = this.s, /* das Ziel der Etappe, nicht die eigene Nebenarbeit */ G = (st.ctx as CrewCtx | null)?.asks ?? st.goal, fly = st.running && ['travel', 'land', 'fly', 'liftoff', 'align', 'alt', 'thrust'].includes(G.kind), rest = !fly || C.active.length < 2 || g.mode !== 'flight' || C.fast || C.at.quiet || C.at.rescue || C.at.launch !== null || st.cine || st.radio.busy; if (!fly || g.mode === 'cruise') this.kind = '';
    const k = `${st.step}/${st.stage?.id}/${G.kind}/${g.world.ref.id}/${C.members.find((m) => m.station === 'pilot' && !m.lost)?.slot}` /* wer gerade erst übernommen hat, bekommt seine Zeit */, d = G.pos?.()?.distanceTo(g.ship.pos) ?? 1e98; if (k !== this.kind) { this.kind = fly && g.mode !== 'cruise' ? k : ''; this.best = 1e99; this.stuck = 0; } if (d < this.best * 0.98) { this.best = d; this.stuck = 0; } else if (!rest) this.stuck += C.active.some((m) => m.body) ? dt / 2 /* noch jemand draußen: doppelt so lange warten, aber nicht ewig */ : g.ship.landed || g.ship.speed < 3 ? dt * 1.6 /* das Schiff steht ganz: da fliegt wirklich niemand */ : dt;
    const L_ = C.active.filter((m) => m.station !== 'pilot' && !m.body && !m.away && !m.menu), n = this.stuck < 75 || !L_.length ? -1 : Math.floor((this.stuck - 75) / 25), mine = n >= 0 && L_[n % L_.length]?.me; if (!mine) { if (this.asked >= 0) { this.asked = -1; C.ui.withdraw('steuer'); } return; } if (this.asked === n) return; this.asked = n; const p = C.members.find((m) => m.station === 'pilot' && !m.lost);
    void C.ui.offer({ id: 'steuer', text: p ? L(`${p.name} fliegt gerade nicht. Übernehmen`, `${p.name} isn't flying right now. Take over`) : L('Der Pilotensitz ist frei. Übernehmen', "The pilot's seat is free. Take it"), key: '1', sec: 20 }).then((ok) => { if (ok && !C.pilot) (p ? C.seats.wish() : C.takeSeat()); });
  }
  /** Niemand am Steuer, obwohl jemand an Bord ist: nach 20 s wird der Platz angeboten */
  private seat(dt: number, C: Crew) {
    const pilot = C.members.find((m) => m.station === 'pilot' && !m.lost), me = this.g.mode === 'flight' && !C.my.body && !C.pilot; if (me && !pilot && C.active.length === 1 && this.g.ship.landed) { C.takeSeat(); return; } /* allein: ohne Umweg */ this.empty = this.g.ship.landed && !pilot && me ? this.empty + dt : 0; if (!this.empty) { if (this.offered) { this.offered = false; C.ui.withdraw('seat'); } return; }
    if (this.empty > 20 && !this.offered) { this.offered = true; void C.ui.offer({ id: 'seat', text: L('Der Pilotensitz ist frei. Übernehmen', "The pilot's seat is free. Take it"), key: '1', sec: 20 }).then((ok) => { if (ok) C.takeSeat(); }); }
  }

  // ---------- Kurs ----------
  /** Wer nicht fliegt, schlägt vor */
  suggest(t: { body: string; place?: string }): boolean {
    const g = this.g, C = g.crew!, a = this.s.canTravel(t.body, t.place), ui = g.get('ui'); if (!a.ok) { if (a.reason) ui?.notify?.(a.reason, 'warn'); return false; } const b = BODIES.findIndex((x) => x.id === t.body); if (b < 0) return false; C.signal('course', [b, t.place ? PLACES.findIndex((p) => p.id === t.place) + 1 : 0]); ui?.notify?.(L(`Vorgeschlagen: ${BODY[t.body].name}`, `Suggested: ${BODY[t.body].name}`)); return false;
  }
  private course(dt: number, C: Crew) {
    const s = this.s, g = this.g, W = C.signals('course'), nav = s.nav, k = nav ? `${nav.body}|${nav.place ?? ''}` : ''; if (k !== this.navKey) { this.navKey = k; this.navT = 0; } else if (g.mode !== 'cruise') this.navT += dt; if (g.mode === 'cruise' && W.has(C.me)) C.signal('course', null);
    for (const m of C.members) {
      const v = W.get(m.slot), id = v ? v.join() : ''; if (!v) { this.wishes.delete(m.slot); continue; } const b = BODIES[v[0]], p = v[1] ? PLACES[v[1] - 1] : undefined; if (!b || (v[1] && p?.body !== b.id)) continue;
      if (this.wishes.get(m.slot) !== id) { this.wishes.set(m.slot, id); if (!m.me) g.get('ui')?.notify?.(L(`${m.name} schlägt vor: ${p?.name ?? b.name}`, `${m.name} suggests: ${p?.name ?? inText(b.id)}`), 'info'); }
      /* Der Pilot rührt sich nicht: nach 45 s genügt der Wunsch, wenn er zum Auftrag passt */ if (C.pilot && nav && g.mode === 'flight' && this.navT > 45 && nav.body === b.id && (!p || !nav.place || PLACE[nav.place] === p) && s.canLaunch().ok) { this.navT = 0; s.travel(nav); }
    }
  }
  /** T im Reiseflug: mehr als die Hälfte der Aktiven will abkürzen */
  vote() { const C = this.g.crew!; C.signal('cruise', C.feed('c')?.seq ?? 1); }
  private cruise(C: Crew) {
    const c = this.g.get('cruise'), on = this.g.mode === 'cruise' && !!c?.active; if (!on) { if (this.ballot >= 0) { this.ballot = -1; C.ui.vote(null); C.signal('cruise', null); } return; }
    const seq = C.feed('c')?.seq ?? 1, V = C.signals('cruise'), have = C.active.filter((m) => V.get(m.slot)?.[0] === seq).length, need = (C.active.length >> 1) + 1; if (have !== Math.max(0, this.ballot)) { this.ballot = have; C.ui.vote(have && have < need ? { id: 'cruise', have, need, key: 'T' } : null); } if (have >= need && c.progress < 0.93) c.skip();
  }
}
