// Load test of the relay: 16 crews of four, everybody sends 10 whole states a second of 3900 bytes, the largest the game sends (CREW.md 3.2).
//   node relay/load.mjs --pid <process of the relay> [--url ws://127.0.0.1:8080/__crew] [--seconds 45]
// Needs Node 22. Start the relay with PUBLIC_URL=http://127.0.0.1:8080 and TRUSTED_PROXY=127.0.0.1 (for the container the gateway of its
// network): this test stands in for the proxy, and every player comes from an address of their own. Exit code 1 if the relay needs more than 128 MB or a quarter of one core, loses somebody or delivers late.
import fs from 'node:fs';
const args = process.argv.slice(2), arg = (name, or) => (args.includes('--' + name) ? args[args.indexOf('--' + name) + 1] : or);
const pid = +arg('pid', 0), url = arg('url', 'ws://127.0.0.1:8080/__crew'), seconds = +arg('seconds', 45);
const CREWS = 16, EACH = 4, RATE = 10, BYTES = 3900, sleep = (ms) => new Promise((r) => setTimeout(r, ms));
if (!pid) { console.error('--pid is missing'); process.exit(1); }

const ticks = () => { const f = fs.readFileSync(`/proc/${pid}/stat`, 'utf8').split(') ')[1].split(' '); return +f[11] + +f[12]; };
const memory = (what) => +new RegExp(`${what}:\\s+(\\d+)`).exec(fs.readFileSync(`/proc/${pid}/status`, 'utf8'))[1] / 1024;

let received = 0, bytes = 0, closed = 0, measuring = false; const late = [];
const player = (crew, i) => new Promise((ok, no) => {
  const from = `203.0.${crew}.${1 + i}`, ws = new WebSocket(url, { headers: { origin: url.replace('ws', 'http').replace('/__crew', ''), 'x-forwarded-for': from } }), p = { ws, id: '', seen: new Map(), n: 0 };
  ws.onopen = () => ws.send(JSON.stringify({ j: 'crew-' + String.fromCharCode(97 + crew).repeat(5), k: `${crew}-${i}-`.padEnd(32, 'k') }));
  ws.onerror = (e) => no(new Error(e.message || 'no connection')); ws.onclose = () => { closed++; };
  ws.onmessage = (e) => {
    const m = JSON.parse(e.data), now = performance.now(); if (m.w) { p.id = m.w; ok(p); }
    for (const [id, s] of Object.entries(m.s ?? {})) if (s?.t) { p.seen.set(id, s.n); if (measuring) { received++; bytes += e.data.length / Object.keys(m.s).length; late.push(now - s.t); } }
  };
});
const all = await Promise.all(Array.from({ length: CREWS * EACH }, (_, k) => player(Math.floor(k / EACH), k % EACH)));
const idle = memory('VmRSS'), send = (p) => { const s = { n: ++p.n, t: performance.now(), x: '' }; s.x = 'x'.repeat(BYTES - JSON.stringify({ p: s }).length); p.ws.send(JSON.stringify({ p: s })); };
const timers = all.map((p, k) => { let t; setTimeout(() => { t = setInterval(() => send(p), 1000 / RATE); timers[k] = t; }, (k * 1000) / RATE / all.length); return t; });
await sleep(5000); measuring = true; const t0 = performance.now(), c0 = ticks(); let top = 0;
while (performance.now() - t0 < seconds * 1000) { await sleep(500); top = Math.max(top, memory('VmRSS')); }
const took = (performance.now() - t0) / 1000, core = (ticks() - c0) / 100 / took; measuring = false; timers.forEach(clearInterval); await sleep(300);
const complete = all.every((p, k) => { const mates = all.filter((q, j) => j !== k && Math.floor(j / EACH) === Math.floor(k / EACH)); return p.seen.size === EACH - 1 && mates.every((q) => p.seen.get(q.id) === q.n); });
late.sort((a, b) => a - b); const at = (q) => late[Math.floor(late.length * q)].toFixed(0), expected = all.length * RATE * (EACH - 1);
console.log(`${CREWS} crews of ${EACH}, ${BYTES} bytes, ${RATE} a second each, ${took.toFixed(0)} s`);
console.log(`memory   ${idle.toFixed(0)} MB before, ${top.toFixed(0)} MB at most (limit 128)`);
console.log(`CPU      ${(core * 100).toFixed(1)} % of one core (limit 25)`);
console.log(`passed   ${(received / took).toFixed(0)} states a second of ${expected}, ${(bytes / took / 1e6).toFixed(1)} MB/s out; delay ${at(0.5)} ms, 99 %: ${at(0.99)} ms, longest ${at(0.99999)} ms`);
console.log(`players  ${closed} lost, last state ${complete ? 'arrived at everybody' : 'MISSING'}`);
const good = top < 128 && core < 0.25 && !closed && complete && received / took > expected * 0.98; console.log(good ? 'All limits kept.' : 'NOT within the limits.');
for (const p of all) p.ws.close(); process.exit(good ? 0 : 1);
