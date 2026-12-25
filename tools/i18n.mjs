// Prüft die Zweisprachigkeit: node tools/i18n.mjs [--all]
// 1. L(de, en): beide Fassungen vorhanden, gleiche eingesetzte Werte, kein Deutsch im Englischen  2. deutsche Texte außerhalb von L()  3. lines.json, log.json vollständig
import fs from 'node:fs'; import path from 'node:path'; import { parseAst } from 'rolldown/parseAst';
const root = path.resolve(import.meta.dirname, '..'), ALL = process.argv.includes('--all'), out = [], say = (f, s, why, t) => out.push(`${path.relative(root, f)}:${s}  ${why}  ${JSON.stringify(t).slice(0, 170)}`);
const GER = /[äöüÄÖÜß„]|\b(der|die|das|den|dem|des|ein|eine|einen|einem|einer|und|oder|nicht|noch|mit|für|von|vom|zum|zur|auf|aus|bei|ist|sind|wird|werden|hat|haben|wir|dir|dich|dein|deine|ohne|über|unter|nach|erst|kein|keine|schon|hier|dort|wenn|dann|aber|auch|nur|sehr|mehr|Zurück|Weiter|Schub|Fahrwerk|Schleuse|Anzug|Mond|Erde|Sonne|Merkur|Neptun|Krater|Tage|Stunden|Meter|Höhe|Tiefe|Druck|Kurs|Ziel|Licht|Leiter|Aussteigen|Einsteigen|Landen|Steigen|Sinken|Karte|Ton|Taste|Maus|Leertaste|Umschalt|EIN|AUS)\b/;
const KEYS = new Set((fs.existsSync(`${root}/tools/i18n.allow`) ? fs.readFileSync(`${root}/tools/i18n.allow`, 'utf8') : '').split('\n').map((x) => x.split('  #')[0].trim()).filter(Boolean));
const walk = (d) => fs.readdirSync(d, { withFileTypes: true }).flatMap((e) => (e.isDirectory() ? walk(`${d}/${e.name}`) : /\.ts$/.test(e.name) ? [`${d}/${e.name}`] : [])); let calls = 0;
for (const f of walk(`${root}/src`).filter((x) => !x.endsWith('/autoplay.ts') /* Prüfspieler, nur Entwicklermeldungen */)) {
  const src = fs.readFileSync(f, 'utf8'), ast = parseAst(src, { lang: 'ts' }), line = (p) => src.slice(0, p).split('\n').length;
  const texts = (n, acc = []) => { if (!n || typeof n !== 'object') return acc; if (n.type === 'Literal' && typeof n.value === 'string') acc.push(n.value); else if (n.type === 'TemplateElement') acc.push(n.value.cooked ?? ''); for (const k in n) if (k !== 'type' && typeof n[k] === 'object') (Array.isArray(n[k]) ? n[k] : [n[k]]).forEach((c) => texts(c, acc)); return acc; };
  const holes = (n, acc = []) => { if (!n || typeof n !== 'object') return acc; if (n.type === 'TemplateLiteral') acc.push(n.expressions.length); for (const k in n) if (k !== 'type' && typeof n[k] === 'object') (Array.isArray(n[k]) ? n[k] : [n[k]]).forEach((c) => holes(c, acc)); return acc; };
  const visit = (n, dev) => {
    if (!n || typeof n !== 'object') return;
    if (n.type === 'CallExpression') { const c = n.callee, name = c.type === 'MemberExpression' ? `${c.object.name ?? ''}.${c.property.name ?? ''}` : c.name; if (/^LL?$/.test(name) && /core\/i18n|'\.\/i18n/.test(src)) { calls++; const [a, b] = n.arguments, s = line(n.start); if (!b) say(f, s, 'ohne Englisch', src.slice(n.start, n.end)); else { const en = texts(b); for (const t of en) if (GER.test(t) && !KEYS.has(t)) say(f, s, 'Deutsch im Englischen', t); const ha = holes(a).reduce((x, y) => x + y, 0), hb = holes(b).reduce((x, y) => x + y, 0); if (ha !== hb && ALL) say(f, s, `Einsetzungen ${ha}/${hb}`, src.slice(n.start, n.end)); if (en.join('') === '' && texts(a).join('') !== '') say(f, s, 'Englisch leer', texts(a).join('|')); } return; }
      if (/^console\./.test(name) || /\.warn$/.test(name)) dev = true; }
    if (n.type === 'ThrowStatement') dev = true; if (n.type === 'ImportDeclaration') return;
    const t = n.type === 'Literal' && typeof n.value === 'string' ? n.value : n.type === 'TemplateElement' ? n.value.cooked ?? '' : null;
    if (t && !dev && GER.test(t.replace(/\/\*.*?\*\/|\/\/.*$/gms, '')) && !KEYS.has(t.trim()) && !/[{};]\s*\n|gl_|vec[234]|uniform |varying /.test(t)) say(f, line(n.start), 'nicht übersetzt', t);
    for (const k in n) if (k !== 'type' && typeof n[k] === 'object') (Array.isArray(n[k]) ? n[k] : [n[k]]).forEach((c) => visit(c, dev));
  }; visit(ast, false);
}
for (const l of JSON.parse(fs.readFileSync(`${root}/src/story/lines.json`, 'utf8'))) if (!l.en || GER.test(l.en)) out.push('lines.json ' + l.id);
for (const e of ['log.json', 'crew/log.json'].flatMap((f) => JSON.parse(fs.readFileSync(`${root}/src/story/${f}`, 'utf8')))) { const b = e.en; if (!b) { out.push('log.json ohne en: ' + e.id); continue; } for (const k of ['title', 'place', 'text', 'source']) if (e[k] && !b[k]) out.push(`log.json ${e.id}.${k}`); if ((b.facts ?? []).length !== (e.facts ?? []).length) out.push(`log.json ${e.id}.facts Anzahl`); const s = [b.title, b.place, b.text, ...(b.facts ?? []).flat()].join(' '); if (GER.test(s)) out.push(`log.json ${e.id} Deutsch: ${GER.exec(s)[0]}`); }
console.log(out.join('\n')); console.log(`${calls} Textpaare, ${out.length} offen`); process.exitCode = out.length ? 1 : 0;
