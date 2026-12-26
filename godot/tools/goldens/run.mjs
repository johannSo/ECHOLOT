// Writes the reference data in godot/goldens from the TypeScript game, without a browser.
//   node godot/tools/goldens/run.mjs [name…]     all exporters, or only the named ones (ephemeris height tiles …)
//   story:m0-m1                                  only one part of an exporter that is split (see PARTS)
//   --out <dir>   other target folder            --twice   run everything two times and compare byte for byte
// Every exporter (or part) gets its own process and its own copy of the game code. At most three run at the same time.
import fs from 'node:fs';
import path from 'node:path';
import zlib from 'node:zlib';
import { spawn } from 'node:child_process';
import { HOME, as, bundle, free, load, macro, makeEnv, rng } from '../../../tests/baseline/env.mjs';

const NAMES = ['ephemeris', 'height', 'tiles', 'atmosphere', 'bodies', 'flight', 'eva', 'evaship', 'story', 'wire', 'crew', 'score', 'sound', 'ui', 'screens', 'looks', 'plumes', 'weather', 'dive', 'displays', 'machinefx', 'shipfx', 'clouds', 'rocksites', 'lake', 'icesites', 'conamaracrew', 'crewparts', 'crewfigures', 'crewsound'];
// Slow exporters are split into parts that run independently, each writing its own file.
const PARTS = {
  score: ['answer', 'fights'],
  sound: ['story', 'action'],
  wire: ['records', 'start', 'machine', 'dive', 'ice', 'storm', 'vote'],
  story: ['m0-m1', ...['normal', 'auto', 'ruhig', 'eilig'].flatMap((style) => ['answer', 'listen'].flatMap((ending) => ['de', 'en'].map((lang) => `${style}-${ending}-${lang}`)))],
};
const THREADS = 3; // the machine is shared, see BRIEF.md
const args = process.argv.slice(2);
const option = (name, fallback) => {
  const i = args.indexOf('--' + name);
  return i < 0 ? fallback : args[i + 1];
};
const cwd = process.cwd();
const out = path.resolve(cwd, option('out', path.join(HOME, 'godot/goldens')));
const child = option('child', null);
process.chdir(HOME);

if (child) {
  await exportOne(child);
  process.exit(0);
}

const names = args.filter((a, i) => !a.startsWith('--') && args[i - 1] !== '--out');
const jobs = (names.length ? names : NAMES).flatMap((n) => {
  const [name, part] = n.split(':');
  if (!NAMES.includes(name) || (part && !PARTS[name]?.includes(part))) throw new Error(`unknown exporter ${n}, known: ${NAMES.join(' ')}`);
  return part || !PARTS[name] ? [n] : PARTS[name].map((p) => `${name}:${p}`);
});
const second = args.includes('--twice') ? fs.mkdtempSync('/tmp/echolot-goldens-') : null;
await runAll([out, ...(second ? [second] : [])].flatMap((dir) => jobs.map((job) => ({ job, dir }))));
if (second) {
  const files = fs.readdirSync(second).sort();
  const different = files.filter((f) => !fs.existsSync(path.join(out, f)) || !fs.readFileSync(path.join(out, f)).equals(fs.readFileSync(path.join(second, f))));
  fs.rmSync(second, { recursive: true });
  console.log(different.length ? `DIFFERENT: ${different.join(', ')}` : `identical: ${files.length} files`);
  process.exit(different.length ? 1 : 0);
}

async function runAll(queue) {
  const failed = [];
  const worker = async () => {
    while (queue.length) {
      const { job, dir } = queue.shift();
      fs.mkdirSync(dir, { recursive: true });
      const code = await new Promise((resolve) => {
        spawn(process.execPath, [import.meta.filename, '--child', job, '--out', dir], { stdio: 'inherit' }).on('exit', resolve);
      });
      if (code !== 0) failed.push(job);
    }
  };
  await Promise.all(Array.from({ length: THREADS }, worker));
  if (failed.length) {
    console.error('FAILED: ' + failed.join(', '));
    process.exit(1);
  }
}

/** One value per line where it is short enough, so that git diffs stay readable. */
function pretty(value, indent = '') {
  const flat = JSON.stringify(value);
  if (flat === undefined) return 'null';
  if (flat.length <= 200 || typeof value !== 'object' || value === null) return flat;
  const deeper = indent + ' ';
  if (Array.isArray(value)) {
    if (value.every((v) => typeof v === 'number')) return flat;
    return `[\n${value.map((v) => deeper + pretty(v, deeper)).join(',\n')}\n${indent}]`;
  }
  const rows = Object.entries(value).filter(([, v]) => v !== undefined).map(([k, v]) => `${deeper}${JSON.stringify(k)}: ${pretty(v, deeper)}`);
  return `{\n${rows.join(',\n')}\n${indent}}`;
}

async function exportOne(job) {
  const [name, part] = job.split(':');
  const started = Date.now();
  // Node leaves "self" undefined; the terrain worker needs it.
  globalThis.self ??= globalThis;
  const file = await bundle({ entry: path.join(HOME, 'godot/tools/goldens', name + '.ts'), out: path.join(HOME, 'node_modules/.goldens', `${name}-${process.pid}`) });
  // The game code draws from its own seeded generator. three.js also calls Math.random (four times per
  // object, for uuids); C# has no such calls, so they must not advance the generator of the game.
  const text = fs.readFileSync(file, 'utf8').replaceAll('Math.random', '__gameRandom');
  fs.writeFileSync(file, `const __gameRandom = () => globalThis.__echolotEnvs.get(new URL(import.meta.url).searchParams.get('c')).gameRandom();\n${text}`);

  const instances = [];
  const context = {
    home: HOME,
    /** Which part of a split exporter this process makes */
    part: part ?? null,
    macro,
    rng,
    /** The console of the game code is caught (errors make the export fail), so exporters report through this. */
    log: (...a) => console.log(`${job}:`, ...a),
    /** A new copy of the exporter and all game code, with its own language, clock, storage and random numbers. */
    async fresh({ seed = 12345, lang = 'de', ...rest } = {}) {
      const env = makeEnv({ name, seed: 1, lang, ...rest });
      env.draws = 0;
      const next = rng(seed);
      env.gameRandom = () => {
        env.draws++;
        return next();
      };
      env.fetch = async (url) => {
        const target = path.join(HOME, 'public', String(url).replace(/^\//, ''));
        return fs.existsSync(target) ? new Response(fs.readFileSync(target)) : new Response(null, { status: 404 });
      };
      // Exporters that build a terrain ask nothing of its threads; those that need answers call the worker themselves.
      env.Worker = class {
        postMessage() {}
        terminate() {}
      };
      instances.push(env);
      const module = await load(file, env);
      return { env, module, run: (f) => as(env, f), free: () => free(env) };
    },
    write(target, data) {
      const json = Buffer.from(pretty(data) + '\n');
      const bytes = target.endsWith('.gz') ? zlib.gzipSync(json, { level: 9 }) : json;
      fs.writeFileSync(path.join(out, target), bytes);
      console.log(`${job}: ${target} ${(bytes.length / 1024).toFixed(0)} kB${target.endsWith('.gz') ? ` (${(json.length / 1024).toFixed(0)} kB unpacked)` : ''}`);
    },
  };
  try {
    const first = await context.fresh();
    await first.module.default(context, first);
  } finally {
    fs.rmSync(path.dirname(file), { recursive: true, force: true });
  }
  const errors = instances.flatMap((e) => e.errors);
  if (errors.length) throw new Error(`${job}: the game reported errors:\n${[...new Set(errors)].slice(0, 10).join('\n')}`);
  console.log(`${job}: done in ${((Date.now() - started) / 1000).toFixed(1)} s`);
}
