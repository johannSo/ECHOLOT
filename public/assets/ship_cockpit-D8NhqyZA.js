var e=`# Credits: cockpit of the Kormoran (\`public/assets/ship/cockpit.glb\`)

Model, lettering, atlases and light map are produced reproducibly with \`tools/cockpit/make.sh\`. No real logos.

| File | Source (URL) | Author | Licence | Changes |
|---|---|---|---|---|
| cockpit.glb: geometry, control panels, light map, paint patterns, quilted fabric | tools/cockpit/ | ECHOLOT project | own work | generated in code, light map calculated with Blender Cycles |
| cockpit.glb: dirt on the windows | https://ambientcg.com/view?id=SurfaceImperfections001, …003, …007 | ambientCG (Lennart Demes) | CC0 1.0 | mixed, used as a mask for colour and opacity |
| cockpit.glb: scratches on the windows | https://ambientcg.com/view?id=Scratches002 | ambientCG (Lennart Demes) | CC0 1.0 | used as a mask |
| cockpit.glb: fingerprints on the windows | https://ambientcg.com/view?id=Fingerprints002 | ambientCG (Lennart Demes) | CC0 1.0 | used as a mask |
| cockpit.glb: fabric of harnesses, pockets, glare shield | https://ambientcg.com/view?id=Fabric030 | ambientCG (Lennart Demes) | CC0 1.0 | desaturated, scaled, coloured |
| cockpit.glb: wall covering | https://ambientcg.com/view?id=Fabric048 | ambientCG (Lennart Demes) | CC0 1.0 | desaturated, scaled, coloured |
| Lettering in the textures | https://github.com/google/fonts/tree/main/ofl/barlowcondensed | Jeremy Tribby (The Barlow Project Authors) | SIL OFL 1.1 | rendered into bitmaps, font file not included |
| Lettering in the textures, typeface of the screens | https://github.com/google/fonts/tree/main/ofl/b612mono | The B612 Project Authors (Airbus, ENAC, Intactile Design) | SIL OFL 1.1 | rendered into bitmaps; web font via @fontsource/b612-mono (see ui.md) |

Used for visual comparison only, not included: NASA photos jsc2011e067676, s135e007350, KSC-04pd1563, jsc2022e044162, jsc2022e044163, jsc2022e044165 (images.nasa.gov) and a photo of the Shuttle cockpit (Wikimedia Commons).

Used only as tools during the build: xatlas (MIT), Blender (GPL), glTF-Transform (MIT), meshoptimizer (MIT).
`;export{e as default};