// Decides what happens to every source file. Nothing is written here.
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { basename, join } from 'node:path';

/** Bundles an old vite build left in the top directory: `<name>-<8 character hash>.<ext>`. Only applied there. */
export const BUNDLE = /-[A-Za-z0-9_-]{8}\.(js|css|wasm|webp|bin|woff2?)$/;

/** Never loaded by the game. If one is needed after all, delete its line here. */
export const UNUSED = {
  'astronaut/astronaut_fp.glb': 'only named in labelsEn.ts, no code loads it',
  'bodies/earth/height_i16_2048x1024.bin.gz': 'Earth has no terrain',
  'bodies/neptune/rings.png': 'rings.ts computes these rings from numbers',
  'bodies/uranus/rings.png': 'rings.ts computes these rings from numbers',
  'bodies/saturn/rings_unlit.png': 'rings.ts uses rings.png and rings_tau.f32.bin',
  'bodies/titan/sea.webp': 'the shore comes from the height data',
  'props/ice_blocks_chaos.glb': 'only named in a comment in sites/common.ts',
  'sky/stars.json': 'only named in a comment; stars.bin holds the data',
  'surface/clear_deep_ice_layers.webp': 'no code loads it',
  'surface/clear_deep_ice_orm.webp': 'no code loads it',
};

/**
 * Models whose geometry, skeleton or clips our own code reads too (Assets.Geometry). An export only holds what Godot made of a
 * model, so these get a second file `<name>.geometry` without pictures.
 */
export const GEOMETRY = ['astronaut/astronaut.glb', 'astronaut/astronaut_lod1.glb', 'astronaut/astronaut_seat.glb', 'creatures/enc_fan.glb', 'creatures/eur_grazer_hi.glb', 'creatures/eur_grazer_lo.glb', 'props/capsule.glb', 'props/daedalus_station.glb',
  'props/enc_crevice.glb', 'props/ice_ceiling_a.glb', 'props/ice_ceiling_b.glb', 'props/knocker.glb', 'props/lot_camp.glb', 'props/mars_overhang.glb',
  'props/nereus_reef.glb', 'props/rocks_ice.glb', 'props/rocks_mars.glb', 'props/titan_cobbles.glb'];

/** The weights src/ui/fonts.css imports. */
export const FONTS = {
  barlow: [400, 500, 600],
  'barlow-condensed': [200, 300, 400, 500],
  'b612-mono': [400],
};

const files = (dir) => readdirSync(dir, { withFileTypes: true, recursive: true })
  .filter((e) => e.isFile())
  .map((e) => join(e.parentPath, e.name).slice(dir.length + 1))
  .sort();

/**
 * Jobs `{ out, kind, src, clip?, voice? }` plus everything left out.
 * `out` is relative to game/assets, `src` is absolute.
 */
export function makePlan(repo) {
  const root = join(repo, 'public/assets');
  const jobs = [];
  const left = { bundle: [], unused: [], fonts: [] };
  const problems = [];
  const manifest = join(repo, 'src/audio/manifest.json');
  const clips = readClips(manifest);
  const voices = { voice: readVoices(root, 'voice'), 'voice-en': readVoices(root, 'voice-en') };
  const seen = new Set();

  for (const rel of files(root)) {
    const src = join(root, rel);
    const top = rel.split('/')[0];
    seen.add(rel);
    if (!rel.includes('/') && BUNDLE.test(rel)) left.bundle.push(rel);
    else if (rel in UNUSED) left.unused.push(rel);
    else if (top === 'fonts') left.fonts.push(rel);
    else if (rel === 'voice/index.json' || rel === 'voice-en/index.json') continue;
    else if (rel.endsWith('.webm')) {
      const out = rel.replace(/\.webm$/, '.ogg');
      if (clips.has(rel)) jobs.push({ out, kind: 'audio', src, clip: clips.get(rel) });
      else if (voices[top]?.has(basename(rel))) jobs.push({ out, kind: 'audio', src, clip: null });
      else problems.push(`${rel}: in no manifest`);
    } else if (rel.endsWith('.glb')) {
      jobs.push({ out: rel, kind: 'glb', src });
      if (GEOMETRY.includes(rel)) jobs.push({ out: rel.replace(/\.glb$/, '.geometry'), kind: 'geometry', src });
    }
    else if (rel.endsWith('.gz')) jobs.push({ out: rel.slice(0, -3), kind: 'gunzip', src });
    else if (rel.endsWith('.ktx2')) jobs.push({ out: rel, kind: 'ktx2', src });
    else if (/\.(webp|png|bin|json)$/.test(rel)) jobs.push({ out: rel, kind: 'copy', src });
    else problems.push(`${rel}: no rule for this type`);
  }
  for (const rel of clips.keys()) if (!seen.has(rel)) problems.push(`${rel}: in the audio manifest but not on disk`);
  for (const [dir, set] of Object.entries(voices)) {
    for (const file of set) if (!seen.has(`${dir}/${file}`)) problems.push(`${dir}/${file}: in the voice index but not on disk`);
  }
  for (const rel of GEOMETRY) if (!seen.has(rel)) problems.push(`${rel}: listed for its geometry but not on disk`);
  for (const rel of Object.keys(UNUSED)) if (!seen.has(rel)) problems.push(`${rel}: listed as unused but not on disk`);

  // Pictures of the interface: vite takes them from src/, the hashed copies in public/assets are left out above.
  for (const file of files(join(repo, 'src/ui/thumbs'))) {
    jobs.push({ out: `ui/thumbs/${file}`, kind: 'copy', src: join(repo, 'src/ui/thumbs', file) });
  }
  jobs.push({ out: 'ui/cockpit.webp', kind: 'copy', src: join(repo, 'src/crew/ui/cockpit.webp') });

  // Baked light of the caves (tools/sites/bake_occ.mjs), next to the code of the places.
  for (const file of files(join(repo, 'src/entities/sites/data')).filter((f) => f.endsWith('.bin'))) {
    jobs.push({ out: `sites/${file}`, kind: 'gunzip', src: join(repo, 'src/entities/sites/data', file) });
  }

  for (const [family, weights] of Object.entries(FONTS)) {
    const dir = join(repo, 'node_modules/@fontsource', family);
    for (const w of weights) {
      const file = `${family}-latin-${w}-normal.woff2`;
      jobs.push({ out: `fonts/${file}`, kind: 'copy', src: join(dir, 'files', file) });
    }
    jobs.push({ out: `fonts/LICENSE-${family}.txt`, kind: 'copy', src: join(dir, 'LICENSE') });
  }
  for (const j of jobs) if (!existsSync(j.src)) problems.push(`${j.src}: missing`);
  return { jobs, left, problems, manifest, voiceIndex: (dir) => join(root, dir, 'index.json') };
}

function readClips(path) {
  const clips = new Map();
  eachClip(readJson(path), (dir, clip) => clips.set(`audio/${dir}/${clip.file}`, clip));
  return clips;
}

const readVoices = (root, dir) => new Set(Object.values(readJson(join(root, dir, 'index.json'))).map((e) => e.file));

/** Calls `f(directory, clip)` for every clip of the audio manifest. */
export function eachClip(manifest, f) {
  for (const track of Object.values(manifest.music)) for (const clip of Object.values(track.stems)) f('music', clip);
  for (const clip of Object.values(manifest.layers)) f('music', clip);
  for (const clip of Object.values(manifest.sfx)) f('sfx', clip);
}

export const readJson = (path) => JSON.parse(readFileSync(path, 'utf8'));
