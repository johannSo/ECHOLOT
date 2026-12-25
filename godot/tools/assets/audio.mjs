// Opus/WebM → Ogg Vorbis q6, 48 kHz, cut to the exact sample.
// Starting ffmpeg takes longer than converting a short sound, so one process handles a whole batch of files.
import { spawn } from 'node:child_process';
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { availableParallelism, tmpdir } from 'node:os';
import { join } from 'node:path';

export const RATE = 48000;
/** Length of the correction after a loop's jump back, in samples (20 ms). */
export const SEAM_FADE = 960;
/** Cross-fade of healSeam() in AudioEngine.ts: the last 200 ms run into the lead-in. */
const HEAL = 0.2 * RATE;
/** ffmpeg's decoder drops 128 samples if a file consists of a single Ogg page. Short sounds get pages of 20 ms instead. */
const pages = (samples) => (samples < 2 * RATE ? ['-page_duration', '20000'] : []);

/** Runs ffmpeg. It starts a thread per file, so `worker` pins it to one CPU: three workers never use more than three. */
function ffmpeg(args, worker) {
  const cpu = availableParallelism() - 1 - worker;
  const all = ['ffmpeg', '-v', 'error', '-nostdin', '-y', ...args];
  const [command, ...rest] = process.platform === 'linux' && cpu >= 0 ? ['taskset', '-c', `${cpu}`, ...all] : all;
  return new Promise((resolve, reject) => {
    const p = spawn(command, rest, { stdio: ['ignore', 'ignore', 'pipe'] });
    let err = '';
    p.stderr.on('data', (d) => (err += d));
    p.on('error', reject);
    p.on('close', (code) => (code || err ? reject(new Error(`ffmpeg: ${err.trim() || `exit code ${code}`}`)) : resolve()));
  });
}

async function inTemp(work) {
  const dir = mkdtempSync(join(tmpdir(), 'echolot-audio-'));
  try {
    return await work(dir);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
}

/** Decodes files to interleaved floats at 48 kHz: `[{ pcm, channels, samples }]`. */
export function decodeAll(paths, worker) {
  return inTemp(async (dir) => {
    const wav = (i) => join(dir, `${i}.wav`);
    await ffmpeg([
      ...paths.flatMap((p) => ['-threads', '1', '-i', p]),
      ...paths.flatMap((_, i) => ['-map', `${i}:a:0`, '-ar', `${RATE}`, '-c:a', 'pcm_f32le', '-bitexact', wav(i)]),
    ], worker);
    return paths.map((_, i) => readWav(wav(i)));
  });
}

function readWav(path) {
  const b = readFileSync(path);
  let channels = 0;
  for (let at = 12; at + 8 <= b.length;) {
    const id = b.toString('latin1', at, at + 4);
    const size = b.readUInt32LE(at + 4);
    if (id === 'fmt ') channels = b.readUInt16LE(at + 10);
    if (id === 'data') {
      if (at + 8 + size > b.length) throw new Error(`${path}: cut off`);
      const start = b.byteOffset + at + 8;
      const pcm = new Float32Array(b.buffer.slice(start, start + size));
      return { pcm, channels, samples: pcm.length / channels };
    }
    at += 8 + size + (size % 2);
  }
  throw new Error(`${path}: no sound data`);
}

/**
 * Cuts a decoded source to what the game should hear: `start`..`end` of the clip (everything for voices), loops healed as
 * in the browser.
 */
export function intended({ pcm, channels, samples }, clip) {
  const from = clip ? Math.round(clip.start * RATE) : 0;
  const to = clip ? Math.round(clip.end * RATE) : samples;
  if (to > samples || to <= from) throw new Error(`${from}..${to} is outside of ${samples} samples`);
  if (clip?.loop) {
    const k = Math.min(HEAL, from);
    for (let i = 0; i < k; i++) {
      const w = 0.5 - 0.5 * Math.cos((Math.PI * (i + 1)) / k);
      for (let c = 0; c < channels; c++) {
        const o = (to - k + i) * channels + c;
        pcm[o] = pcm[o] * (1 - w) + pcm[(from - k + i) * channels + c] * w;
      }
    }
  }
  return { pcm: pcm.slice(from * channels, to * channels), channels, samples: to - from };
}

/** Converts a batch of `{ src, clip }`. Returns `[{ bytes, meta: { samples, channels, seam? } }]`. */
export async function convertAudio(jobs, worker) {
  const wanted = (await decodeAll(jobs.map((j) => j.src), worker)).map((d, i) => intended(d, jobs[i].clip));
  return inTemp(async (dir) => {
    const raw = (i) => join(dir, `${i}.f32`);
    const ogg = (i) => join(dir, `${i}.ogg`);
    wanted.forEach((w, i) => writeFileSync(raw(i), new Uint8Array(w.pcm.buffer, w.pcm.byteOffset, w.pcm.byteLength)));
    await ffmpeg([
      ...wanted.flatMap((w, i) => ['-f', 'f32le', '-ar', `${RATE}`, '-ac', `${w.channels}`, '-i', raw(i)]),
      ...wanted.flatMap((w, i) => ['-map', `${i}:a:0`, '-threads', '1', '-map_metadata', '-1', ...pages(w.samples), '-fflags', '+bitexact',
        '-flags:a', '+bitexact', '-c:a', 'libvorbis', '-q:a', '6', ogg(i)]),
    ], worker);
    const got = await decodeAll(wanted.map((_, i) => ogg(i)), worker);
    return got.map((g, i) => {
      const w = wanted[i];
      if (g.samples !== w.samples || g.channels !== w.channels) {
        throw new Error(`${jobs[i].src}: ${g.samples} samples in ${g.channels} channels instead of ${w.samples} in ${w.channels}`);
      }
      const meta = { samples: g.samples, channels: g.channels };
      if (jobs[i].clip?.loop) meta.seam = seamOf(w, g);
      return { bytes: readFileSync(ogg(i)), meta };
    });
  });
}

/** How much the codec changed the step from the last sample back to the first, per channel. */
export function seamOf(want, got) {
  const last = (want.samples - 1) * want.channels;
  const error = (i) => got.pcm[i] - want.pcm[i];
  return Array.from({ length: want.channels }, (_, c) => Number((error(c) - error(last + c)).toPrecision(6)));
}

/** What the mixer has to do with the first samples of a loop (see the header of assets.mjs). */
export function applySeam(pcm, channels, seam) {
  for (let i = 0; i < SEAM_FADE; i++) {
    const w = 0.5 + 0.5 * Math.cos((Math.PI * i) / SEAM_FADE);
    for (let c = 0; c < channels; c++) pcm[i * channels + c] -= seam[c] * w;
  }
}

/** Bend (second difference) across the jump, and the largest bend anywhere else in the loop. */
export function bends(pcm, channels) {
  const n = pcm.length / channels;
  let jump = 0;
  let inside = 0;
  for (let c = 0; c < channels; c++) {
    const at = (i) => pcm[((i + n) % n) * channels + c];
    const bend = (i) => Math.abs(at(i + 1) - 2 * at(i) + at(i - 1));
    jump = Math.max(jump, bend(-1), bend(0));
    for (let i = 1; i < n - 1; i++) inside = Math.max(inside, bend(i));
  }
  return { jump, inside };
}
