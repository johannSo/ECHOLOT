// The 40 reference views of the port, plus one: the Moon needs three (plan task B4).
//
// `scene` runs in the browser. It loads a place and returns a function that lets game time pass, if the view needs that.
// `E` is the helper from webscene.mjs, `g` the game. Local coordinates at sites: [east, north, height above ground] in metres.

const over = (body, o) => ({ scene: `await E.over('${body}', ${JSON.stringify(o)});` });
const space = (body, o) => ({ scene: `E.space('${body}', ${JSON.stringify(o)}); await E.settle();` });
const site = (id, from, to, fov = 60, before = '') => ({ scene: `await E.site('${id}'); ${before} await E.siteView(${JSON.stringify(from)}, ${JSON.stringify(to)}, ${fov});` });

export const VIEWS = {
  // ---------- 4 from orbit ----------
  orbit_earth_day: over('earth', { lat: 12, lon: -40, alt: 1.2e6, head: 20, pitch: -52, sun: [48, 120] }),
  orbit_earth_limb: over('earth', { lat: -20, lon: 100, alt: 4.1e5, head: 95, pitch: -14, sun: [4, 95] }),
  orbit_jupiter: { ...space('jupiter', { sun: 2.6, side: 1.6, pole: 0.5, fov: 46 }), frames: 420 },
  orbit_saturn: { ...space('saturn', { sun: 3.4, side: 3.0, pole: 1.5, fov: 50 }), frames: 420 },

  // ---------- 11 surfaces, from above and from the ground ----------
  moon_50km: over('moon', { lat: -7.2, lon: 179.18, alt: 5e4, head: 0, pitch: -42, sun: [24] }),
  moon_1200m_down: over('moon', { lat: -5.75, lon: 179.35, alt: 1200, head: 0, pitch: -89.9, sun: [24] }),
  moon_2m_low_sun: over('moon', { lat: -5.70, lon: 179.30, alt: 2, head: 20, pitch: -7, sun: [7, 90] }),
  mercury_orbit: space('mercury', { sun: 1.6, side: 1.5, pole: 0.3 }),
  mercury_ground: over('mercury', { lat: 30, lon: 160, alt: 2, head: 40, pitch: -7, sun: [16, 110] }),
  mars_orbit: over('mars', { lat: -14, lon: -70, alt: 2.6e6, head: 0, pitch: -84, sun: [45] }),
  mars_ground: over('mars', { lat: -5.5, lon: -70.6, alt: 2, head: 200, pitch: -5, sun: [24, 100] }),
  io_orbit: space('io', { sun: 1.0, side: 2.0, pole: 0.2 }),
  io_ground: over('io', { lat: -12, lon: -48, alt: 2, head: 90, pitch: -6, sun: [18, 40] }),
  europa_orbit: space('europa', { sun: 1.7, side: 1.4, pole: 0.4 }),
  europa_ground: over('europa', { lat: 8, lon: 92, alt: 2, head: 270, pitch: -5, sun: [15, 330] }),
  ganymede_orbit: space('ganymede', { sun: 1.7, side: 1.4, pole: 0.3 }),
  ganymede_ground: over('ganymede', { lat: 20, lon: 40, alt: 2, head: 300, pitch: -6, sun: [14, 60] }),
  callisto_orbit: space('callisto', { sun: 1.7, side: 1.4, pole: 0.3 }),
  callisto_ground: over('callisto', { lat: 20, lon: -62, alt: 2, head: 30, pitch: -6, sun: [15, 110] }),
  titan_orbit: space('titan', { sun: 1.3, side: 2.0, pole: 0.3 }),
  titan_ground: over('titan', { lat: -10.3, lon: 167.7, alt: 2, head: 120, pitch: -6, sun: [35, 60] }),
  enceladus_orbit: space('enceladus', { sun: -1.9, side: 1.6, pole: -0.7, look: [0, 0, -0.45] }),
  enceladus_ground: over('enceladus', { lat: 10, lon: 40, alt: 2, head: 100, pitch: -6, sun: [14, 170] }),
  miranda_orbit: space('miranda', { sun: 1.9, side: 1.3, pole: 0.2 }),
  miranda_ground: over('miranda', { lat: -20, lon: 20, alt: 2, head: 60, pitch: -6, sun: [18, 140] }),
  triton_orbit: space('triton', { sun: 1.8, side: 1.4, pole: -0.6 }),
  triton_ground: over('triton', { lat: -25, lon: 60, alt: 2, head: 280, pitch: -6, sun: [12, 200] }),

  // ---------- 7 sites of the story ----------
  site_daedalus: site('daedalus', [4, 2, 1.9], [21.7, 15.8, 2.2], 62),
  site_candor: site('candor', [-69, 56, 1.7], 'biofilm', 62),
  site_conamara: site('conamara', [-44, 8, 1.8], 'capsule', 62),
  site_damascus: { ...site('damascus', { anchor: 'fans', towards: 'crack', distance: 7, up: 1.2 }, 'fans', 62), frames: 300 },
  site_ligeia: site('ligeia', [52, 38, 1.8], [90, 52, -0.5], 62),
  site_triton_feld: site('triton_feld', [-23, 40, 1.8], [-60, 41, 0], 62),
  site_verona: site('verona', { anchor: 'edge', towards: 'landing', distance: 30, up: 1.8 }, { head: 40, pitch: 12 }, 66),

  // ---------- 3 inside clouds ----------
  clouds_venus: { frames: 150, scene: `
    await E.over('venus', { lat: -20, lon: 30, alt: 72500, head: 200, pitch: -14, sun: [35, 120] });` },
  clouds_jupiter: { frames: 540, scene: `await E.floaters(); return () => E.meetFloaters(520);` }, // clear air opens around the herd within 8 s
  clouds_saturn: { frames: 150, scene: `
    await E.over('saturn', { lat: 22, lon: 10, alt: 3000, head: 100, pitch: 0, sun: [24, 60] });` },

  // ---------- 2 under Europa's ice ----------
  dive_grazers: { ship: true, scene: `await E.dive(); return () => E.capsule('graze', [1.5, -3.6, 6.5], 40);` },
  dive_reveal: { ship: true, scene: `await E.dive(); return async () => { await E.capsule('nereus', [-4.4, -4.4, 7.4], 0); g.get('dive').api.reveal(); await E.run(420, 1 / 30, false); };` },

  // ---------- 2 from the cockpit ----------
  cockpit_orbit: { ship: true, scene: `await E.cockpitOrbit();` },
  cockpit_moon: { ship: true, scene: `await E.cockpitMoon();` },
};
