# Sprachaufnahmen erzeugen

Zwei Python-Umgebungen: A = `voxcpm`, `torch==2.9.1` (Synthese); B = `torch==2.9.1`, `faster-whisper`, `speechbrain`,
`transformers`, `onnxruntime`, `praat-parselmouth`, `phonemizer`, `espeakng-loader`, `pyloudnorm`, `librosa`, `num2words` (Prüfung, Mastering).
`refs.json` ordnet jeder Figur ihre Referenz zu: `{"lot": {"ref": "tools/voice/refs/lot.flac"}, "falk": {...}, "johanna": {...}}`.
Die Umgebungsvariable `T` setzt die Zahl der Threads.

1. A: `gen.py raw refs.json 4 fwd` erzeugt Takes; einzelne Zeilen neu: `gen.py raw refs.json 4 ids=m1_01,m2_03 1` (neuer Seed)
2. B: `score.py raw refs.json` misst Tempo, Pausen, Tonhöhe, Lautschrift, MOS, Sprecherähnlichkeit
3. B: `pick.py raw picks.json 9` wählt den besten Take und bestätigt ihn mit Whisper
4. B: `post.py picks.json public/assets/voice` mischt Funk, Kabine und Archivband, schreibt Opus und `index.json`
5. B: `asr.py bericht.json public/assets/voice` und `verify.py public/assets/voice picks.json refs.json` prüfen die ausgelieferten Dateien
6. `node tools/voice/durations.mjs` schreibt die Längen nach `src/story/durations.json`

Zeilen mit `"crew": 1` gehören zum gemeinsamen Spiel und dürfen ohne Aufnahme sein (`verify.py` zählt sie auf, das Spiel zeigt den Untertitel). Zeilen mit `enVoice` bekommen keine eigene englische Aufnahme.

`ttstext.py` enthält die Umschriften für die Aussprache, `style.py` die Regieanweisungen, `splice.py` montiert schwierige Zeilen aus Abschnitten,
`audition.py` erfindet neue Stimmen aus Textbeschreibungen. Der Drehbuchtext bleibt immer in `src/story/lines.json`.

## Englische Fassung

`VLANG=en` schaltet alle Schritte auf das Feld `en` in `src/story/lines.json`, britische Lautschrift und englische Spracherkennung um; Zielordner ist
`public/assets/voice-en`. Referenzen sind `refs/{lot,falk,johanna}_en.flac`: englische Takes, die der deutschen Stimme am ähnlichsten sind
(Sprecherähnlichkeit gemessen). Mit den deutschen Referenzen wanderte die Stimme von Zeile zu Zeile.
