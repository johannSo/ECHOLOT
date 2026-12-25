#!/usr/bin/env node
// ECHOLOT starten: node start.mjs  (braucht nur Node ≥ 18, keine Installation, kein Internet)
// Gemeinsam spielen: Das Spiel öffnet das eigene Netz von selbst, sobald jemand ein Schiff bereitstellt. Von Anfang an: node start.mjs --lan, mit einer bestimmten eigenen Adresse (etwa von einem VPN): --lan=25.1.2.3
// Auf einem Server hinter einem Proxy mit https: PUBLIC_URL=https://echolot.example.com (nur unter dieser Adresse gibt es dort die Vermittlung), im Container dazu LISTEN=0.0.0.0. Siehe Dockerfile und README
import http from 'node:http'; import fs from 'node:fs'; import path from 'node:path'; import os from 'node:os'; import crypto from 'node:crypto'; import { fileURLToPath } from 'node:url'; import { spawn } from 'node:child_process';
const root = path.join(path.dirname(fileURLToPath(import.meta.url)), 'dist'), index = path.join(root, 'index.html');
if (!fs.existsSync(path.join(root, 'index.html'))) { console.error('Ordner "dist" fehlt. Einmalig bauen mit: npm install && npm run build\nFolder "dist" is missing. Build it once with: npm install && npm run build'); process.exit(1); }
const T = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.mjs': 'text/javascript', '.css': 'text/css', '.json': 'application/json', '.wasm': 'application/wasm', '.webp': 'image/webp', '.png': 'image/png', '.jpg': 'image/jpeg', '.svg': 'image/svg+xml', '.webm': 'audio/webm', '.woff2': 'font/woff2', '.glb': 'model/gltf-binary', '.ktx2': 'image/ktx2', '.bin': 'application/octet-stream' };

// ---------- Wer fragt? (docs/CREW.md 3.7) ----------
// Host muss die Adresse sein, auf der die Anfrage ankam (sonst könnte eine fremde Seite ihren Namen auf diesen Rechner zeigen lassen), Origin dieselbe Seite. Die Marke bekommt nur, wer am eigenen Rechner über localhost oder 127.0.0.1 lädt
const ip = (a) => String(a ?? '').replace(/^::ffff:/, ''), loop = (a) => ip(a).startsWith('127.'), token = crypto.randomBytes(24).toString('base64url');
// Mit PUBLIC_URL zählt auch die öffentliche Adresse; die Marke gibt es dort nie. Den Rechner des Mitspielers nennt dann der Proxy (letzter Eintrag in X-Forwarded-For)
const PUB = (() => { const t = process.env.PUBLIC_URL; if (!t) return null; try { const u = new URL(t); if (/^https?:$/.test(u.protocol)) return u; } catch { /* Meldung unten */ } console.error(`PUBLIC_URL muss eine ganze Adresse sein, zum Beispiel https://echolot.example.com, nicht: ${t}\nPUBLIC_URL must be a full address, for example https://echolot.example.com, not: ${t}`); process.exit(1); })(), viaPub = (q) => !!PUB && q.headers.host === PUB.host;
const hostOk = (q) => { if (viaPub(q)) return true; const a = ip(q.socket.localAddress), m = /^([a-z0-9.]{1,64})(?::(\d{1,5}))?$/i.exec(q.headers.host ?? ''); return !!m && +(m[2] ?? 80) === q.socket.localPort && (m[1] === a || (loop(a) && m[1].toLowerCase() === 'localhost')); };
const sameSite = (q) => hostOk(q) && q.headers.origin === (viaPub(q) ? PUB.origin : 'http://' + q.headers.host), inner = (q) => !viaPub(q) && loop(q.socket.localAddress) && loop(q.socket.remoteAddress) && hostOk(q), known = (t) => { const a = Buffer.from(String(t ?? '')), b = Buffer.from(token); return a.length === b.length && crypto.timingSafeEqual(a, b); };

let realRoot; const handle = (q, r) => {
  let p; try { p = decodeURIComponent(new URL(q.url, 'http://x').pathname); if (p.includes('\0')) throw 0; } catch { r.writeHead(400).end(); return; }
  if (p === '/__lan') { askLan(q, r); return; } if (p === '/__crew') { r.writeHead(426, { Upgrade: 'websocket' }).end(); return; }
  const f = path.join(root, p.endsWith('/') ? p + 'index.html' : p); if (!f.startsWith(root + path.sep)) { r.writeHead(403).end(); return; }
  const answer = (size, send) => { const h = { 'X-Echolot': '1', 'Content-Type': T[path.extname(f)] ?? 'application/octet-stream', 'Cache-Control': p.includes('/assets/') ? 'max-age=3600' : 'no-cache', 'Accept-Ranges': 'bytes' };
    const m = /bytes=(\d*)-(\d*)/.exec(q.headers.range ?? ''); if (m && (m[1] || m[2])) { const a = m[1] ? +m[1] : Math.max(0, size - +m[2]), b = m[1] && m[2] ? Math.min(+m[2], size - 1) : size - 1; if (a > b) { r.writeHead(416).end(); return; } r.writeHead(206, { ...h, 'Content-Range': `bytes ${a}-${b}/${size}`, 'Content-Length': b - a + 1 }); if (q.method === 'HEAD') r.end(); else send({ start: a, end: b }); }
    else { r.writeHead(200, { ...h, 'Content-Length': size }); if (q.method === 'HEAD') r.end(); else send(); } };
  const file = () => fs.stat(f, (e, s) => { if (e || !s.isFile()) { r.writeHead(404).end(); return; }
    // Die Startseite erfährt, dass es hier eine Vermittlung gibt; das übrige Spiel geht unverändert hinaus
    if (f === index && hostOk(q)) { fs.readFile(f, 'utf8', (x, t) => { if (x) { r.writeHead(404).end(); return; } const b = Buffer.from(t.replace('</head>', () => `<meta name="echolot-crew" content="${inner(q) ? token : ''}"></head>`)); answer(b.length, (o) => r.end(o ? b.subarray(o.start, o.end + 1) : b)); }); return; }
    answer(s.size, (o) => { const st = fs.createReadStream(f, o); st.on('error', () => r.destroy()); r.on('close', () => st.destroy()); st.pipe(r); }); });
  // Im Netz auch keine Verknüpfung, die aus dem Ordner hinausführt
  if (loop(q.socket.localAddress)) file(); else fs.realpath(f, (e, x) => { if (e || !x.startsWith((realRoot ??= fs.realpathSync(root)) + path.sep)) r.writeHead(404).end(); else file(); });
};

// ---------- Eigenes Netz: ein weiterer Lauscher je privater IPv4-Adresse, erst auf Wunsch ----------
const lanArg = process.argv.find((a) => a === '--lan' || a.startsWith('--lan=')), wantLan = !!lanArg, extra = (lanArg?.slice(6) ?? '').split(',').filter(Boolean), lan = new Map();
// Private Bereiche; 100.64 bis 100.127 benutzt Tailscale, Hamachi und Radmin haben eigene und sind nur am Namen zu erkennen. Wahrscheinlichste Adresse zuerst
const usable = () => Object.entries(os.networkInterfaces()).flatMap(([name, l]) => (l ?? []).filter((a) => (a.family === 'IPv4' || a.family === 4) && !a.internal && (/^(10\.|192\.168\.|172\.(1[6-9]|2\d|3[01])\.|100\.(6[4-9]|[7-9]\d|1[01]\d|12[0-7])\.)/.test(a.address) || /hamachi|radmin/i.test(name) || extra.includes(a.address))).map((a) => ({ name, address: a.address }))).map((u) => ({ ...u, rank: (extra.includes(u.address) ? -20 : 0) + (/vir|vbox|vmnet|docker|br-|wsl|hyper|veth/i.test(u.name) ? 10 : 0) + (u.address.startsWith('192.168.') ? 0 : u.address.startsWith('10.') ? 1 : u.address.startsWith('172.') ? 2 : 3) })).sort((a, b) => a.rank - b.rank).slice(0, 16);
const openNow = async () => {
  const list = usable(), fresh = list.filter((u) => !lan.has(u.address)); for (const [a, s] of lan) if (!list.some((u) => u.address === a)) { s.close(); lan.delete(a); }
  await Promise.all(fresh.map((u) => new Promise((ok) => { const s = http.createServer(handle).on('upgrade', upgrade); s.maxConnections = 256; s.on('error', () => { lan.delete(u.address); ok(); }); s.listen(port, u.address, () => { lan.set(u.address, s); ok(); }); })));
  const urls = list.filter((u) => lan.has(u.address)).map((u) => ({ name: u.name, url: `http://${u.address}:${port}/` })); if (fresh.some((u) => lan.has(u.address))) console.log(REACH(urls)); return urls;
};
let lanBusy = Promise.resolve([]); const openLan = () => (lanBusy = lanBusy.then(openNow, openNow));
const REACH = (l) => `  Im eigenen Netz erreichbar, solange dieses Fenster offen ist. Den Link für Freunde zeigt das Spiel unter „Gemeinsam fliegen“:\n  Reachable on your own network while this window is open. The game shows the link for friends under "Fly together":\n${l.map((x) => `    ${x.url}  (${x.name})\n`).join('')}`, NOLAN = '  Keine Adresse im eigenen Netz gefunden, die sich öffnen lässt. Eine bestimmte eigene Adresse: --lan=ADRESSE\n  Found no address on your own network that can be opened. To use one of your own addresses: --lan=ADDRESS\n';
const askLan = async (q, r) => { const j = (c, o) => { r.writeHead(c, { 'Content-Type': 'application/json', 'Cache-Control': 'no-store', Connection: 'close' }).end(JSON.stringify(o)); }; if (!inner(q) || !sameSite(q) || !known(q.headers['x-echolot-token'])) j(403, []); else if (q.method !== 'POST') j(405, []); else j(200, await openLan()); };
// --lan, während ECHOLOT schon läuft: das laufende Fenster darum bitten
const ask = (n, method, p, headers = {}) => new Promise((res) => { const q = http.request({ host: '127.0.0.1', port: n, path: p, method, headers, timeout: 3000 }, (a) => { let t = ''; a.setEncoding('utf8'); a.on('data', (d) => { if (t.length < 1e6) t += d; }); a.on('end', () => res(a.statusCode === 200 ? t : '')); a.on('error', () => res('')); }); q.on('error', () => res('')); q.on('timeout', () => { q.destroy(); res(''); }); q.end(); });
const lanElsewhere = async (n) => { const t = /<meta name="echolot-crew" content="([\w-]+)">/.exec(await ask(n, 'GET', '/'))?.[1], a = t && await ask(n, 'POST', '/__lan', { Origin: `http://127.0.0.1:${n}`, 'X-Echolot-Token': t, 'Content-Length': 0 }); let l = []; try { l = JSON.parse(a || '[]'); } catch { /* ältere Fassung */ } console.log(l.length ? REACH(l) : NOLAN); };

// ---------- Vermittlung für die Mannschaft: WebSocket auf /__crew ----------
// Hinein: {"j": Raum, "k": eigener Schlüssel}, {"p": ganzes Objekt}, {"l": 1}. Hinaus: {"w": Kennung, "s": alle}, {"s": {Kennung: Objekt | null}}, alle 5 s {} als Lebenszeichen.
// Behalten wird je Spieler nur das neueste Objekt; wer langsam liest, bekommt weniger Zwischenstände, nie einen Rückstau. Die Kennung ist der Hash des Schlüssels: Nach einem Abriss ist man wieder derselbe, auch nach einem Neustart dieses Programms, und niemand kann sich für einen anderen ausgeben
const MAXFRAME = 6144, MAXROOM = 8, MAXSOCK = 32, /** je fremdem Rechner, damit einer allein nicht alles belegt */ MAXADDR = 8, /** bleiben für diesen Rechner frei */ OWN = 4, RATE = 60, /* nach einem Stocken im Funknetz kommt alles auf einmal */ BURST = 300, SLOW = 65536, rooms = new Map(), socks = new Set(); let beat = null, beats = 0;
const frame = (op, b) => { const n = b.length, h = n < 126 ? Buffer.from([0x80 | op, n]) : n < 65536 ? Buffer.from([0x80 | op, 126, n >> 8, n & 255]) : Buffer.from([0x80 | op, 127, 0, 0, 0, 0, n >>> 24, (n >> 16) & 255, (n >> 8) & 255, n & 255]); return Buffer.concat([h, b]); };
const out = (c, op, b) => { if (!c.shut && c.s.writable) c.s.write(frame(op, Buffer.from(b))); };
const flush = (c) => { c.timer = null; if (c.shut || !c.dirty.size || c.s.writableLength > SLOW) return; /* „drain“ holt es nach */ const r = rooms.get(c.room); c.sent = Date.now(); out(c, 1, `{"s":{${[...c.dirty].map((id) => `"${id}":${r?.get(id)?.data ?? 'null'}`).join()}}}`); c.dirty.clear(); };
const tell = (id, room, not) => { for (const c of rooms.get(room)?.values() ?? []) if (c !== not) { c.dirty.add(id); if (c.dirty.size > 64) c.s.destroy(); else c.timer ??= setTimeout(flush, Math.max(0, 33 - (Date.now() - c.sent)), c); } };
const gone = (c) => { const r = rooms.get(c.room); clearTimeout(c.timer); if (r?.get(c.id) !== c) return; r.delete(c.id); if (r.size) tell(c.id, c.room); else rooms.delete(c.room); };
const shut = (c, code) => { if (c.shut) return; const b = Buffer.alloc(2); b.writeUInt16BE(code); if (c.s.writable) c.s.end(frame(8, b)); c.shut = true; c.buf = Buffer.alloc(0); gone(c); setTimeout(() => c.s.destroy(), 1000).unref(); };
const message = (c, text) => {
  const m = JSON.parse(text); if (!m || typeof m !== 'object' || Array.isArray(m)) return shut(c, 1008);
  if (typeof m.j === 'string' && !c.room) {
    if (!/^crew-[a-z0-9]{5}$/.test(m.j) || (m.k !== undefined && !(typeof m.k === 'string' && /^[\w-]{16,64}$/.test(m.k)))) return shut(c, 1008); const id = crypto.createHash('sha256').update(`${m.j}|${m.k ?? crypto.randomUUID()}`).digest('base64url').slice(0, 12), r = rooms.get(m.j) ?? new Map(), old = r.get(id); if (!old && r.size >= MAXROOM) return shut(c, 4001);
    c.id = id; c.room = m.j; if (old) c.data = old.data; r.set(id, c); rooms.set(m.j, r); if (old) shut(old, 4002); out(c, 1, `{"w":"${id}","s":{${[...r.values()].filter((o) => o !== c).map((o) => `"${o.id}":${o.data}`).join()}}}`); tell(id, m.j, c);
  } else if (c.room && m.p && typeof m.p === 'object' && !Array.isArray(m.p)) { const t = JSON.stringify(m.p); /* 1e20 wird beim Schreiben länger */ if (Buffer.byteLength(t) > MAXFRAME) return shut(c, 1009); c.data = t; tell(c.id, c.room, c); } else shut(c, c.room && m.l === 1 ? 1000 : 1008);
};
const receive = (c, d) => {
  if (c.shut) return; c.seen = Date.now(); let b = c.buf.length ? Buffer.concat([c.buf, d]) : d;
  while (b.length >= 2) {
    const op = b[0] & 15, n7 = b[1] & 127; let n = n7, o = 2; if (b[0] & 0x70 || !(b[1] & 0x80) || (op > 7 && n > 125) || ![0, 1, 2, 8, 9, 10].includes(op)) return shut(c, 1002); if (!(b[0] & 0x80) || op === 0 || op === 2) return shut(c, 1003);
    if (n7 === 127) return shut(c, 1009); if (n7 === 126) { if (b.length < 4) break; n = b.readUInt16BE(2); o = 4; } if (n > MAXFRAME) return shut(c, 1009); if (b.length < o + 4 + n) break;
    c.left = Math.min(BURST, c.left + ((c.seen - c.last) / 1000) * RATE); c.last = c.seen; if (--c.left < 0) return shut(c, 1008);
    const k = b.subarray(o, o + 4), p = Buffer.from(b.subarray(o + 4, o + 4 + n)); for (let i = 0; i < n; i++) p[i] ^= k[i & 3]; b = b.subarray(o + 4 + n);
    if (op === 8) return shut(c, 1000); if (op === 9 && c.s.writableLength < SLOW) out(c, 10, p); if (op === 1) { let t; try { t = new TextDecoder('utf-8', { fatal: true }).decode(p); message(c, t); } catch { return shut(c, 1007); } if (c.shut) return; }
  }
  c.buf = Buffer.from(b); /* Kopie, damit kein großer Block hängen bleibt */
};
const pulse = () => { const t = Date.now(), ping = ++beats % 3 === 0; for (const c of socks) { if (t - c.seen > 40000) c.s.destroy(); else if (!c.room && t - c.born > 10000) shut(c, 1008); else if (c.s.writableLength === 0) { out(c, 1, '{}'); if (ping) out(c, 9, ''); } } };
function upgrade(q, s, head) {
  s.on('error', () => s.destroy()); const no = (code, text) => { s.end(`HTTP/1.1 ${code} ${text}\r\nConnection: close\r\nContent-Length: 0\r\n\r\n`); setTimeout(() => s.destroy(), 1000).unref(); }, key = q.headers['sec-websocket-key'] ?? ''; s.on('end', () => s.destroy());
  if (q.url !== '/__crew') return no(404, 'Not Found'); if (!sameSite(q)) return no(403, 'Forbidden'); if (q.method !== 'GET' || String(q.headers.upgrade).toLowerCase() !== 'websocket' || q.headers['sec-websocket-version'] !== '13' || !/^[A-Za-z0-9+/]{22}==$/.test(key)) return no(400, 'Bad Request'); const from = viaPub(q) ? String(q.headers['x-forwarded-for'] ?? '').split(',').pop().trim() || ip(s.remoteAddress) : ip(s.remoteAddress); if (socks.size >= MAXSOCK || (!loop(from) && ([...socks].filter((c) => !loop(c.from)).length >= MAXSOCK - OWN || [...socks].filter((c) => c.from === from).length >= MAXADDR))) return no(503, 'Service Unavailable');
  const t = Date.now(), c = { s, from, id: '', room: '', data: '{}', dirty: new Set(), timer: null, sent: 0, buf: Buffer.alloc(0), seen: t, born: t, last: t, left: BURST, shut: false }; s.setTimeout(0); s.setNoDelay(true); s.write(`HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: ${crypto.createHash('sha1').update(key + '258EAFA5-E914-47DA-95CA-C5AB0DC85B11').digest('base64')}\r\n\r\n`);
  socks.add(c); beat ??= setInterval(pulse, 5000); s.on('close', () => { c.shut = true; gone(c); socks.delete(c); if (!socks.size) { clearInterval(beat); beat = null; } }); s.on('drain', () => flush(c)); s.on('data', (d) => receive(c, d)); if (head.length) receive(c, head);
}

const srv = http.createServer(handle).on('upgrade', upgrade);
const say = (u) => console.log(`\n  ECHOLOT läuft:       ${u}\n  ECHOLOT is running:  ${u}\n\n  Dieses Fenster offen lassen, solange du spielst. Beenden mit Strg+C\n  Keep this window open while you play. Press Ctrl+C to quit\n`);
const open = (u) => { if (process.argv.includes('--no-open')) return; const c = process.platform === 'darwin' ? ['open', [u]] : process.platform === 'win32' ? ['cmd', ['/c', 'start', '', u]] : ['xdg-open', [u]]; try { spawn(c[0], c[1], { stdio: 'ignore', detached: true }).on('error', () => {}).unref(); } catch { /* Browser bitte selbst öffnen */ } };
const LISTEN = process.env.LISTEN || '127.0.0.1'; let port = +(process.env.PORT || 4280); const first = port, addr = (n) => `http://127.0.0.1:${n}/`;
// Läuft ECHOLOT schon, wird dieselbe Adresse benutzt: Spielstand und Einstellungen hängen im Browser an ihr
const mine = (n) => new Promise((res) => { const q = http.request(addr(n), { method: 'HEAD', timeout: 1500 }, (a) => { a.resume(); res(a.headers['x-echolot'] === '1'); }); q.on('error', () => res(false)); q.on('timeout', () => { q.destroy(); res(false); }); q.end(); });
srv.on('error', async (e) => {
  if (e.code !== 'EADDRINUSE' || port >= first + 20) { console.error(e.message); process.exit(1); }
  if (await mine(port)) { console.log(`\n  ECHOLOT läuft schon:         ${addr(port)}\n  ECHOLOT is already running:  ${addr(port)}\n`); open(addr(port)); if (wantLan) await lanElsewhere(port); setTimeout(() => process.exit(0), 600); return; } srv.listen(++port, LISTEN);
});
srv.on('listening', () => { say(addr(port)); open(addr(port)); if (wantLan) openLan().then((l) => { if (!l.length) console.log(NOLAN); }); }); srv.listen(port, LISTEN);
