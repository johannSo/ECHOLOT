var e=`# Credits – Stimmen (public/assets/voice)

Alle Stimmen sind **vollständig synthetisch**. Es wurde keine reale Person geklont: Die drei Referenzstimmen
(\`tools/voice/refs/*.flac\`) wurden vom Modell allein aus einer Textbeschreibung erfunden („Voice Design“).
Ines Falk, LOT und Johanna Arndt sind Figuren des Spiels. Die Sprachausgabe ist KI-generiert.

| Datei | Quelle | Urheber | Lizenz | Änderungen |
|---|---|---|---|---|
| \`public/assets/voice/*.webm\` (130 Clips) | Eigene Synthese mit [openbmb/VoxCPM2](https://huggingface.co/openbmb/VoxCPM2) (Snapshot 7936080b), Text: \`src/story/lines.json\` | ECHOLOT-Projekt; Modell: OpenBMB / VoxCPM Team | Modellgewichte und Code Apache-2.0 (Modellkarte: „free for commercial use“); Ausgabe gehört zum Projekt | Auswahl aus mehreren Takes je Zeile (meist 3–4, schwierige Zeilen bis 14; \`m8_04\` aus vier Abschnitten montiert), Schnitt, EQ, De-Esser, Kompression, Funk-/Kabinen-/Archivklang, −18 LUFS, Opus 56 kbit/s |
| \`public/assets/voice-en/*.webm\` (130 Clips) | wie oben, englischer Text (Feld \`en\` in \`src/story/lines.json\`) | ECHOLOT-Projekt; Modell: OpenBMB / VoxCPM Team | wie oben | englische Fassung, auf dieselbe Weise hergestellt |
| \`tools/voice/refs/{lot,falk,johanna}.flac\` | wie oben (Voice Design aus Text, \`tools/voice/audition.py\`) | ECHOLOT-Projekt | wie oben | keine |
| \`tools/voice/refs/{lot,falk,johanna}_en.flac\` | wie oben (englische Takes, erzeugt mit den deutschen Referenzstimmen) | ECHOLOT-Projekt | wie oben | keine |

Nur als Werkzeug zur Prüfung benutzt, nicht ausgeliefert:

| Werkzeug | Quelle | Lizenz | Zweck |
|---|---|---|---|
| Whisper large-v3-turbo (über faster-whisper) | https://github.com/SYSTRAN/faster-whisper, https://huggingface.co/openai/whisper-large-v3-turbo | MIT | Rücktranskription, WER |
| wav2vec2-lv-60-espeak-cv-ft | https://huggingface.co/facebook/wav2vec2-lv-60-espeak-cv-ft | Apache-2.0 | Lautschrift-Kontrolle der Aussprache |
| espeak-ng (über phonemizer/espeakng-loader) | https://github.com/espeak-ng/espeak-ng | GPL-3.0 (nur lokal ausgeführt) | Soll-Lautschrift |
| UTMOS22 strong (ONNX) | https://huggingface.co/OpenVoiceOS-Model-Exports/utmos-onnx | MIT | Natürlichkeit (MOS-Schätzung) |
| spkrec-ecapa-voxceleb | https://huggingface.co/speechbrain/spkrec-ecapa-voxceleb | Apache-2.0 | Sprecher-Konsistenz |
| Praat (parselmouth), librosa, SciPy, pyloudnorm, FFmpeg/libopus | – | GPL-3.0 / ISC / BSD / MIT / LGPL+BSD (nur Werkzeuge) | Tonhöhe, Mastering, Kodierung |
`;export{e as default};