#!/usr/bin/env python3
"""Writes core/Crew/Data/nfc.txt: what Unicode's canonical composition (NFC) needs, for core/Crew/Nfc.cs.

Core runs without the globalisation data of the system, and there string.Normalize changes nothing.
Lines: "d" character = its full decomposition; "p" first second = composed character; "c" class = ranges of characters.
"""
import sys
import unicodedata as u
from pathlib import Path

out = [f'# Unicode {u.unidata_version}, written by tools/nfc.py']
hangul = range(0xAC00, 0xAC00 + 11172)
characters = [c for c in range(sys.maxunicode + 1) if not 0xD800 <= c < 0xE000 and c not in hangul]
line = lambda cs: ' '.join(f'{ord(c):X}' for c in cs)

for c in characters:
    full = u.normalize('NFD', chr(c))
    if full != chr(c):
        out.append(f'd {c:X} {line(full)}')
for c in characters:
    parts = u.decomposition(chr(c)).split()
    if len(parts) == 2 and not parts[0].startswith('<') and u.normalize('NFC', chr(c)) == chr(c):
        out.append(f'p {parts[0].lstrip("0")} {parts[1].lstrip("0")} {c:X}')
classes = {}
for c in characters:
    k = u.combining(chr(c))
    if not k:
        continue
    ranges = classes.setdefault(k, [])
    if ranges and ranges[-1][1] == c - 1:
        ranges[-1][1] = c
    else:
        ranges.append([c, c])
for k, ranges in sorted(classes.items()):
    out.append(f'c {k} ' + ' '.join(f'{a:X}' if a == b else f'{a:X}-{b:X}' for a, b in ranges))
target = Path(__file__).parent.parent / 'core/Crew/Data/nfc.txt'
target.parent.mkdir(exist_ok=True)
target.write_text('\n'.join(out) + '\n')
print(len(out), 'lines,', target.stat().st_size, 'bytes')
