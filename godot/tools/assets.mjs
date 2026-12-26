#!/usr/bin/env node
/**
 * Fills godot/game/assets from public/assets, keeping the relative paths.
 *
 *   node godot/tools/assets.mjs            convert what is missing or changed
 *   node godot/tools/assets.mjs --check    write nothing, compare every output with its source, exit 1 on any difference
 *
 * WHAT HAPPENS TO WHICH FILE (rules: assets/plan.mjs)
 *   .glb                  meshopt unpacked, attributes as floats, _AFAN/_ARIG → TEXCOORD_2 (xy) + TEXCOORD_3 (zw).
 *                         Godot joins both into CUSTOM0. Embedded pictures (all WebP, no KTX2) stay as they are.
 *   .geometry             second copy of the models in GEOMETRY without pictures, for our own code
 *   .webm                 → .ogg (Vorbis q6, 48 kHz), cut to start..end, loops healed first like healSeam() in AudioEngine.ts
 *   .gz                   unpacked
 *   .ktx2                 marked as linear (else Godot unpacks them; shaders read colour maps with source_color); where the last mip levels (2x1, 1x1) are missing, the smallest one is repeated, because
 *                         Godot refuses incomplete chains
 *   .webp .png .bin .json copied unchanged. height.bin and site_*.bin are gzip streams inside, as in the
 *                         browser version: look for 1f 8b and use GZipStream.
 *   fonts/                from node_modules/@fontsource, the eight weights of src/ui/fonts.css
 *   ui/                   interface pictures from src/ui/thumbs and src/crew/ui/cockpit.webp
 * Left out and printed: old vite bundles in the top directory (`<name>-<8 character hash>.<ext>`), public/assets/fonts,
 * and the files in UNUSED.
 *
 * CHANGED NAMES
 *   audio/**.webm, voice/*.webm, voice-en/*.webm → .ogg    (adapted in audio/manifest.json and voice*\/index.json)
 *   gas/noise128.bin.gz → gas/noise128.bin                 (named in src/render/globe.ts only)
 *   src/audio/manifest.json → audio/manifest.json
 *
 * AUDIO MANIFEST: start is 0, end = dur = samples / 48000, `samples` is exact. Voice index: exact `duration`, plus `samples`.
 * Loops also carry `seam`, one number per channel: the step Vorbis adds where the loop jumps back. The mixer removes it with
 *   x[i] -= seam[channel] * (0.5 + 0.5 * cos(PI * i / 960))     for the first 960 samples, on every pass.
 *
 * NVorbis returns up to 448 samples too many at the end of some files (its TotalSamples is right): stop reading at `samples`.
 *
 * GODOT: imported or raw?
 *   Imported (ResourceLoader): .glb and .woff2. Raw (FileAccess): everything else; .ktx2 also loads through ResourceLoader.
 *   Settings for models are in SCENE_PARAMS below; pictures stay inside the scene, block-compressed
 *   with mip levels by game/import/pack_pictures.gd.
 *   Godot would import .webp, .png and .ogg by itself, so these get a `.import` file with importer="keep", which also puts
 *   them into an export unchanged. .ktx2 and .json need nothing. .bin and .txt only reach an export through the preset's
 *   include filter: include_filter="assets/*". Never use .gdignore here: it would keep the files out of the export.
 *
 * assets/.converted.json (Godot skips dot files) remembers the hashes of sources and results.
 */
import { createHash } from 'node:crypto';
import { existsSync, mkdirSync, readdirSync, readFileSync, renameSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, extname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { gunzipSync } from 'node:zlib';
import { applySeam, bends, convertAudio, decodeAll, intended, seamOf } from './assets/audio.mjs';
import { compareGlb, convertGlb, geometryOnly } from './assets/glb.mjs';
import { completeMips, isLinear, markLinear, sameMips } from './assets/ktx2.mjs';
import { eachClip, makePlan, readJson } from './assets/plan.mjs';

/** Raise the number when the rule changes, so that old results are replaced. */
const VERSION = { copy: 1, gunzip: 1, ktx2: 2, glb: 2, geometry: 1, audio: 1 };
const PARALLEL = 3;

const REPO = resolve(dirname(fileURLToPath(import.meta.url)), '../..');
const OUT = join(REPO, 'godot/game/assets');
const STATE = join(OUT, '.converted.json');

const KEEP = '[remap]\n\nimporter="keep"\n';
const SCENE = {
  importer: '"scene"',
  importer_version: '1',
  type: '"PackedScene"',
};
/** Settings that must hold for models; Godot adds the rest of the file. */
const SCENE_PARAMS = {
  'nodes/use_name_suffixes': 'false', // names like "x_col" are plain names here
  'nodes/use_node_type_suffixes': 'false',
  'meshes/generate_lods': 'false', // the game has its own steps, and shaders move the vertices
  'gltf/embedded_image_handling': '3', // inside the scene and lossless …
  'import_script/path': '"res://import/pack_pictures.gd"', // … until this packs them as BC1/BC3/BC5 with mip levels
};

const sha = (bytes) => createHash('sha1').update(bytes).digest('hex');
const typeOf = (path) => extname(path).slice(1) || '(none)';

function put(rel, bytes) {
  const path = join(OUT, rel);
  mkdirSync(dirname(path), { recursive: true });
  writeFileSync(`${path}.tmp`, bytes);
  renameSync(`${path}.tmp`, path);
}

/** Runs `work(batch, worker)` for all batches, PARALLEL at a time, and collects errors instead of stopping. */
async function pool(batches, work) {
  const errors = [];
  let next = 0;
  await Promise.all(Array.from({ length: PARALLEL }, async (_, worker) => {
    while (next < batches.length) {
      const batch = batches[next++];
      try {
        await work(batch, worker);
      } catch (e) {
        errors.push(`${batch.length > 1 ? `${batch[0].out} … ${batch.at(-1).out}` : batch[0].out}: ${e.message}`);
      }
    }
  }));
  return errors;
}

/** Audio in batches of similar length, music file by file and first; everything else one by one. */
function inBatches(jobs) {
  const length = (j) => j.clip?.dur ?? 10;
  const audio = jobs.filter((j) => j.kind === 'audio').sort((a, b) => length(b) - length(a));
  const batches = [];
  for (const j of audio) {
    const last = batches.at(-1);
    if (last && length(last[0]) < 40 && last.length < 24) last.push(j);
    else batches.push([j]);
  }
  return [...batches, ...jobs.filter((j) => j.kind !== 'audio').map((j) => [j])];
}

const keyOf = (job, bytes) => sha(JSON.stringify([job.kind, VERSION[job.kind], sha(bytes), job.clip ? [job.clip.start, job.clip.end, job.clip.loop] : null]));

/** Converts one batch, writes the results and returns what is worth remembering about each. */
async function convert(batch, worker) {
  if (batch[0].kind === 'audio') {
    const results = await convertAudio(batch, worker);
    results.forEach((r, i) => put(batch[i].out, r.bytes));
    return results.map((r) => ({ hash: sha(r.bytes), ...r.meta }));
  }
  const [{ kind, out, src }] = batch;
  const bytes = readFileSync(src);
  const rules = { copy: (b) => b, gunzip: gunzipSync, ktx2: (b) => markLinear(completeMips(b)), glb: convertGlb, geometry: geometryOnly };
  const result = await rules[kind](bytes);
  put(out, result);
  return [{ hash: sha(result) }];
}

/** Audio manifest and voice indexes, with the exact lengths of the new files. */
function writtenJson(plan, state) {
  const ogg = (file) => file.replace(/\.webm$/, '.ogg');
  const manifest = readJson(plan.manifest);
  eachClip(manifest, (dir, clip) => {
    clip.file = ogg(clip.file);
    const { samples, seam } = state[`audio/${dir}/${clip.file}`];
    Object.assign(clip, { start: 0, end: samples / 48000, dur: samples / 48000, samples });
    if (seam) clip.seam = seam;
  });
  const result = { 'audio/manifest.json': manifest };
  for (const dir of ['voice', 'voice-en']) {
    const index = readJson(plan.voiceIndex(dir));
    for (const line of Object.values(index)) {
      line.file = ogg(line.file);
      line.samples = state[`${dir}/${line.file}`].samples;
      line.duration = line.samples / 48000;
    }
    result[`${dir}/index.json`] = index;
  }
  return Object.entries(result).map(([out, data]) => [out, Buffer.from(`${JSON.stringify(data, null, 1)}\n`)]);
}

/** The `.import` file a result needs, or null if the present one is fine. Godot extends the ones for models. */
function wantedImport(out) {
  const path = join(OUT, `${out}.import`);
  const now = existsSync(path) ? readFileSync(path, 'utf8') : '';
  if (/\.(webp|png|ogg)$/.test(out)) return now === KEEP ? null : KEEP;
  if (!out.endsWith('.glb')) return null;
  const params = Object.entries(SCENE_PARAMS).map(([k, v]) => `${k}=${v}`);
  if (params.every((line) => now.split('\n').includes(line))) return null;
  return `[remap]\n\n${Object.entries(SCENE).map(([k, v]) => `${k}=${v}`).join('\n')}\n\n[params]\n\n${params.join('\n')}\n`;
}

function printPlan({ jobs, left }) {
  const count = {};
  for (const j of jobs) count[`${typeOf(j.src)} → ${typeOf(j.out)}`] = (count[`${typeOf(j.src)} → ${typeOf(j.out)}`] ?? 0) + 1;
  console.log('Files:', Object.entries(count).map(([k, n]) => `${n} ${k}`).join(', '), '+ 3 written JSON');
  const types = {};
  for (const f of left.bundle) types[typeOf(f)] = (types[typeOf(f)] ?? 0) + 1;
  console.log(`Left out: ${left.bundle.length} vite bundles <name>-<hash>.* (${Object.entries(types).map(([k, n]) => `${n} ${k}`).join(', ')})`);
  console.log(`Left out: ${left.fonts.length} files in fonts/, replaced by @fontsource`);
  console.log(`Left out: ${left.unused.length} files no code loads: ${left.unused.join(', ')}`);
}

function printSizes(outs) {
  const sizes = {};
  let total = 0;
  for (const out of outs) {
    const n = readFileSync(join(OUT, out)).length;
    const s = (sizes[typeOf(out)] ??= { files: 0, bytes: 0 });
    s.files++;
    s.bytes += n;
    total += n;
  }
  for (const [type, s] of Object.entries(sizes).sort((a, b) => b[1].bytes - a[1].bytes)) {
    console.log(`  ${type.padEnd(6)} ${String(s.files).padStart(4)} files ${(s.bytes / 1e6).toFixed(1).padStart(7)} MB`);
  }
  console.log(`  total  ${String(outs.length).padStart(4)} files ${(total / 1e6).toFixed(1).padStart(7)} MB`);
}

async function build(plan) {
  const old = existsSync(STATE) ? readJson(STATE) : {};
  const state = {};
  const todo = [];
  for (const job of plan.jobs) {
    const key = keyOf(job, readFileSync(job.src));
    const path = join(OUT, job.out);
    const before = old[job.out];
    if (before?.key === key && existsSync(path) && sha(readFileSync(path)) === before.hash) state[job.out] = before;
    else todo.push({ ...job, key });
  }
  const save = () => {
    const sorted = Object.fromEntries(Object.entries({ ...old, ...state }).sort(([a], [b]) => (a < b ? -1 : 1)));
    put('.converted.json', `${JSON.stringify(sorted, null, 1)}\n`);
  };
  const errors = await pool(inBatches(todo), async (batch, worker) => {
    const metas = await convert(batch, worker);
    batch.forEach((job, i) => (state[job.out] = { key: job.key, ...metas[i] }));
  });
  if (errors.length) {
    save(); // keep what worked for the next run
    return errors;
  }

  let written = todo.length;
  for (const [out, bytes] of writtenJson(plan, state)) {
    const path = join(OUT, out);
    state[out] = { key: 'written', hash: sha(bytes) };
    if (existsSync(path) && readFileSync(path).equals(bytes)) continue;
    put(out, bytes);
    written++;
  }
  let imports = 0;
  for (const out of Object.keys(state)) {
    const text = wantedImport(out);
    if (text === null) continue;
    put(`${out}.import`, text);
    imports++;
  }
  // Results of earlier runs that no longer belong here. Only files this script wrote itself.
  const stale = Object.keys(old).filter((out) => !(out in state));
  for (const out of stale) for (const f of [out, `${out}.import`]) rmSync(join(OUT, f), { force: true });
  for (const out of stale) delete old[out];
  if (written || stale.length || !existsSync(STATE)) save();
  console.log(`Written: ${written} files, ${imports} .import files. Removed: ${stale.length}. Unchanged: ${Object.keys(state).length - written}.`);
  printSizes(Object.keys(state));
  return [];
}

async function check(plan) {
  if (!existsSync(STATE)) return ['nothing converted yet'];
  const state = readJson(STATE);
  const errors = [];
  const expected = new Set(plan.jobs.map((j) => j.out));
  const readable = plan.jobs.filter((j) => {
    if (state[j.out] && existsSync(join(OUT, j.out))) return true;
    errors.push(`${j.out}: missing`);
    return false;
  });

  const total = { sounds: 0, samples: 0, loops: 0, vertices: 0, nodes: 0, clips: 0, images: 0 };
  let worst = { ratio: 0 };
  errors.push(...await pool(inBatches(readable), async (batch, worker) => {
    for (const job of batch) {
      const path = join(OUT, job.out);
      const src = readFileSync(job.src);
      const out = readFileSync(path);
      if (state[job.out].key !== keyOf(job, src)) errors.push(`${job.out}: source changed since the conversion`);
      else if (state[job.out].hash !== sha(out)) errors.push(`${job.out}: result was changed by something else`);
      else if (job.kind === 'copy' && !out.equals(src)) errors.push(`${job.out}: is not the same as its source`);
      else if (job.kind === 'gunzip' && !out.equals(gunzipSync(src))) errors.push(`${job.out}: is not the same as its source`);
      else if (job.kind === 'ktx2' && !(sameMips(src, out) && isLinear(out))) errors.push(`${job.out}: mip levels differ from the source, or not marked linear`);
      else if (job.kind === 'glb') {
        const { errors: different, counts } = await compareGlb(src, out);
        for (const d of different) errors.push(`${job.out}: ${d}`);
        for (const k of Object.keys(counts)) total[k] += counts[k];
      }
    }
    if (batch[0].kind !== 'audio') return;
    const pcm = await decodeAll([...batch.map((j) => j.src), ...batch.map((j) => join(OUT, j.out))], worker);
    batch.forEach((job, i) => checkSound(job, intended(pcm[i], job.clip), pcm[batch.length + i]));
  }));

  function checkSound(job, want, got) {
    const known = state[job.out];
    if (got.samples !== want.samples || got.channels !== want.channels || got.samples !== known.samples) {
      errors.push(`${job.out}: ${got.samples} samples instead of ${want.samples}`);
      return;
    }
    total.samples += got.samples;
    total.sounds++;
    if (!job.clip?.loop) return;
    if (JSON.stringify(seamOf(want, got)) !== JSON.stringify(known.seam)) errors.push(`${job.out}: seam does not match the file`);
    applySeam(got.pcm, got.channels, known.seam);
    const b = bends(got.pcm, got.channels);
    total.loops++;
    if (b.jump / b.inside > worst.ratio) worst = { ratio: b.jump / b.inside, out: job.out };
    if (b.jump > b.inside) errors.push(`${job.out}: click at the jump back: ${b.jump.toExponential(2)}, largest inside ${b.inside.toExponential(2)}`);
  }

  if (!errors.length) {
    for (const [out, bytes] of writtenJson(plan, state)) {
      if (!existsSync(join(OUT, out)) || !readFileSync(join(OUT, out)).equals(bytes)) errors.push(`${out}: does not match the files`);
    }
    for (const out of expected) if (wantedImport(out) !== null) errors.push(`${out}.import: missing or different`);
    console.log(`Audio: ${total.sounds} files with ${total.samples} samples as intended, ${total.loops} loops, bend at the jump at most ${(worst.ratio * 100).toFixed(0)} % of the largest inside (${worst.out})`);
    console.log(`Models: ${total.nodes} nodes, ${total.vertices} vertices, ${total.clips} clips, ${total.images} pictures equal to the source`);
  }
  for (const out of ['audio/manifest.json', 'voice/index.json', 'voice-en/index.json']) expected.add(out);
  errors.push(...countErrors(expected));
  return errors;
}

/** Counts per type on disk against the plan. Files Godot adds next to ours are not counted. */
function countErrors(expected) {
  const errors = [];
  const count = {};
  for (const out of expected) (count[typeOf(out)] ??= [0, 0])[0]++;
  for (const e of readdirSync(OUT, { withFileTypes: true, recursive: true })) {
    if (!e.isFile() || e.name.startsWith('.')) continue;
    const rel = join(e.parentPath, e.name).slice(OUT.length + 1);
    if (rel.endsWith('.import') || rel.endsWith('.uid')) continue;
    if (rel.startsWith('labels_en/') && rel.endsWith('.res')) continue; // written while importing, by game/import/pack_pictures.gd
    if (expected.has(rel)) count[typeOf(rel)][1]++;
    else errors.push(`${rel}: unknown file`);
  }
  for (const [type, [want, got]] of Object.entries(count)) {
    console.log(`  ${type.padEnd(6)} ${got} of ${want}`);
    if (want !== got) errors.push(`${type}: ${got} files instead of ${want}`);
  }
  return errors;
}

const t0 = performance.now();
const plan = makePlan(REPO);
printPlan(plan);
const errors = plan.problems.length ? plan.problems : process.argv.includes('--check') ? await check(plan) : await build(plan);
for (const e of errors) console.error(`ERROR ${e}`);
console.log(`${errors.length ? 'FAILED' : 'OK'} after ${((performance.now() - t0) / 1000).toFixed(1)} s`);
process.exit(errors.length ? 1 : 0);
