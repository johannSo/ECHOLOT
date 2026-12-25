var e=`# Credits: Kreaturen

Alle Dateien dieses Bereichs sind eigene Arbeit, im Code erzeugt. Es wurden keine fremden Modelle, Fotos oder Texturen eingebaut.

| Datei | Quelle (URL) | Autor | Lizenz | Änderungen |
|---|---|---|---|---|
| public/assets/creatures/flesh_detail.webp | eigenes Skript tools/creatures/bake_detail.py | Projekt ECHOLOT | eigene Arbeit | prozedural erzeugt |
| public/assets/creatures/flesh_normal.webp | eigenes Skript tools/creatures/bake_detail.py | Projekt ECHOLOT | eigene Arbeit | prozedural erzeugt |
| public/assets/creatures/eur_grazer_hi.glb, eur_grazer_lo.glb | eigenes Skript tools/creatures/build_grazer.py | Projekt ECHOLOT | eigene Arbeit | Distanzfeld, Marching Cubes, vereinfacht, meshopt |
| public/assets/creatures/enc_fan.glb, enc_fan_net.webp | eigenes Skript tools/creatures/build_fan.py | Projekt ECHOLOT | eigene Arbeit | Space Colonization, meshopt |
| public/assets/creatures/mars_mat.webp | eigenes Skript tools/creatures/build_mat.py | Projekt ECHOLOT | eigene Arbeit | Reaktions-Diffusion |
| src/entities/creatures/*.ts (Geometrie und Shader der übrigen Wesen) | eigener Code | Projekt ECHOLOT | eigene Arbeit | zur Laufzeit erzeugt |

Referenzfotos (nur zum Vergleich angesehen, nicht ausgeliefert): Aufnahmen von NOAA Ocean Exploration und iNaturalist, unter anderem Physalia physalis, Aurelia aurita, Physophora hydrostatica.

Werkzeuge: numpy, scipy, scikit-image, OpenCV, Pillow, gltf-transform, meshoptimizer.
`;export{e as default};