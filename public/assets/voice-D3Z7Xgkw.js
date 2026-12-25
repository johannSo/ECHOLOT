var e=`# Credits: voices (public/assets/voice)

All voices are **fully synthetic**. No real person was cloned: the three reference voices
(\`tools/voice/refs/*.flac\`) were invented by the model from a text description alone (“Voice Design”).
Ines Falk, LOT and Johanna Arndt are characters in the game. The speech is AI-generated.

| File | Source | Author | Licence | Changes |
|---|---|---|---|---|
| \`public/assets/voice/*.webm\` (130 clips) | Own synthesis with [openbmb/VoxCPM2](https://huggingface.co/openbmb/VoxCPM2) (Snapshot 7936080b), text: \`src/story/lines.json\` | ECHOLOT project; model: OpenBMB / VoxCPM Team | model weights and code Apache-2.0 (model card: “free for commercial use”); the output belongs to the project | selected from several takes per line (usually 3–4, difficult lines up to 14; \`m8_04\` assembled from four sections), editing, EQ, de-esser, compression, radio/cabin/archive sound, −18 LUFS, Opus 56 kbit/s |
| \`public/assets/voice-en/*.webm\` (130 clips) | as above, English text (field \`en\` in \`src/story/lines.json\`) | ECHOLOT project; model: OpenBMB / VoxCPM Team | as above | English version, made the same way |
| \`tools/voice/refs/{lot,falk,johanna}.flac\` | as above (Voice Design from text, \`tools/voice/audition.py\`) | ECHOLOT project | as above | none |
| \`tools/voice/refs/{lot,falk,johanna}_en.flac\` | as above (English takes, generated with the German reference voices) | ECHOLOT project | as above | none |

Used only as tools for checking, not shipped:

| Tool | Source | Licence | Purpose |
|---|---|---|---|
| Whisper large-v3-turbo (via faster-whisper) | https://github.com/SYSTRAN/faster-whisper, https://huggingface.co/openai/whisper-large-v3-turbo | MIT | transcription back to text, WER |
| wav2vec2-lv-60-espeak-cv-ft | https://huggingface.co/facebook/wav2vec2-lv-60-espeak-cv-ft | Apache-2.0 | phonetic check of the pronunciation |
| espeak-ng (via phonemizer/espeakng-loader) | https://github.com/espeak-ng/espeak-ng | GPL-3.0 (run locally only) | target phonetic transcription |
| UTMOS22 strong (ONNX) | https://huggingface.co/OpenVoiceOS-Model-Exports/utmos-onnx | MIT | naturalness (MOS estimate) |
| spkrec-ecapa-voxceleb | https://huggingface.co/speechbrain/spkrec-ecapa-voxceleb | Apache-2.0 | speaker consistency |
| Praat (parselmouth), librosa, SciPy, pyloudnorm, FFmpeg/libopus | – | GPL-3.0 / ISC / BSD / MIT / LGPL+BSD (tools only) | pitch, mastering, encoding |
`;export{e as default};