var e=`# Credits: Astronautin/Astronaut Mika, Raumanzug, Handscanner (\`public/assets/astronaut/\`)

Alle Dateien entstehen reproduzierbar mit \`tools/astronaut/\` (Python, C, Node). Anzug, Helm, Tornister, Scanner, Falten (eigene Stoffsimulation), sämtliche Texturen inklusive Haut und Augen, alle Embleme und alle Bewegungen sind eigene Arbeit. Keine echten Logos.

| Datei | Quelle (URL) | Autor | Lizenz | Änderungen |
|---|---|---|---|---|
| astronaut.glb, astronaut_lod1.glb (Kopfform, Mimik-Ziele) | https://github.com/ICT-VGL/ICT-FaceKit (ICT FaceKit Light: Neutralgesicht, Identitäts- und Mimikformen) | USC Institute for Creative Technologies | MIT (Text unten) | Eigene Mischung mehrerer Identitätsformen, Proportionen und Asymmetrie angepasst, beschnitten, auf drei Morph-Ziele (blink, brow, mouth_open) zusammengefasst, neue Texturen |
| astronaut.glb, astronaut_lod1.glb, astronaut_fp.glb (Handform unter dem Handschuh) | https://github.com/makehumancommunity/mpfb2 (MakeHuman-Grundnetz base.obj) | MakeHuman Community | CC0 | Nur die Hand, zu einem Druckhandschuh aufgeweitet, neu gewichtet, neue UVs und Texturen |
| Beschriftungen in den Texturen (Anzug, Scanner, Anzeigen) | https://github.com/google/fonts/tree/main/ofl/barlowcondensed | Jeremy Tribby (The Barlow Project Authors) | SIL OFL 1.1 | In Bitmaps gerendert, Schriftdatei nicht enthalten |
| Beschriftungen auf den Anzeigen | https://github.com/google/fonts/tree/main/ofl/b612mono | The B612 Project Authors (Airbus, ENAC, Intactile Design) | SIL OFL 1.1 | In Bitmaps gerendert, Schriftdatei nicht enthalten |
| Übrige Geometrie und Texturen in astronaut*.glb, scanner.glb, clips.json | tools/astronaut/ | Projekt ECHOLOT | eigene Arbeit | im Code erzeugt |

Referenzfotos, nur zum Vergleich angesehen und nicht ausgeliefert: NASA Image and Video Library (https://images.nasa.gov), Aufnahmen von AxEMU und xEMU sowie Apollo 16 (AS16-113-18339) und Apollo 17 (AS17-147-22526).

Werkzeuge: Blender (bpy), numpy, scipy, Pillow, gltf-transform, meshoptimizer, sharp, Three.js, Playwright.

## Lizenztext ICT FaceKit

MIT License

Copyright (c) 2020 USC Institute for Creative Technologies

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
`;export{e as default};