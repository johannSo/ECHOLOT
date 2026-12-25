var e=`# Credits: astronaut Mika, spacesuit, handheld scanner (\`public/assets/astronaut/\`)

All files are produced reproducibly with \`tools/astronaut/\` (Python, C, Node). Suit, helmet, backpack, scanner, folds (own cloth simulation), all textures including skin and eyes, all emblems and all movements are own work. No real logos.

| File | Source (URL) | Author | Licence | Changes |
|---|---|---|---|---|
| astronaut.glb, astronaut_lod1.glb (head shape, facial expression targets) | https://github.com/ICT-VGL/ICT-FaceKit (ICT FaceKit Light: neutral face, identity and expression shapes) | USC Institute for Creative Technologies | MIT (text below) | Own blend of several identity shapes, proportions and asymmetry adjusted, trimmed, combined into three morph targets (blink, brow, mouth_open), new textures |
| astronaut.glb, astronaut_lod1.glb, astronaut_fp.glb (hand shape under the glove) | https://github.com/makehumancommunity/mpfb2 (MakeHuman base mesh base.obj) | MakeHuman Community | CC0 | Hand only, widened into a pressure glove, new skin weights, new UVs and textures |
| Lettering in the textures (suit, scanner, displays) | https://github.com/google/fonts/tree/main/ofl/barlowcondensed | Jeremy Tribby (The Barlow Project Authors) | SIL OFL 1.1 | Rendered into bitmaps, font file not included |
| Lettering on the displays | https://github.com/google/fonts/tree/main/ofl/b612mono | The B612 Project Authors (Airbus, ENAC, Intactile Design) | SIL OFL 1.1 | Rendered into bitmaps, font file not included |
| Remaining geometry and textures in astronaut*.glb, scanner.glb, clips.json | tools/astronaut/ | ECHOLOT project | own work | generated in code |

Reference photos, viewed for comparison only and not shipped: NASA Image and Video Library (https://images.nasa.gov), pictures of AxEMU and xEMU, and of Apollo 16 (AS16-113-18339) and Apollo 17 (AS17-147-22526).

Tools: Blender (bpy), numpy, scipy, Pillow, gltf-transform, meshoptimizer, sharp, Three.js, Playwright.

## Licence text ICT FaceKit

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