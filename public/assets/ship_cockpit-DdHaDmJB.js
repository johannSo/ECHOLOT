var e=`# Credits: Cockpit der Kormoran (\`public/assets/ship/cockpit.glb\`)

Modell, Beschriftungen, Atlanten und Lichtkarte entstehen reproduzierbar mit \`tools/cockpit/make.sh\`. Keine echten Logos.

| Datei | Quelle (URL) | Autor | Lizenz | Änderungen |
|---|---|---|---|---|
| cockpit.glb: Geometrie, Bedienfelder, Lichtkarte, Lackmuster, Steppstoff | tools/cockpit/ | Projekt ECHOLOT | eigene Arbeit | im Code erzeugt, Lichtkarte mit Blender Cycles berechnet |
| cockpit.glb: Schmutz auf den Scheiben | https://ambientcg.com/view?id=SurfaceImperfections001, …003, …007 | ambientCG (Lennart Demes) | CC0 1.0 | gemischt, als Maske für Farbe und Deckkraft verwendet |
| cockpit.glb: Kratzer auf den Scheiben | https://ambientcg.com/view?id=Scratches002 | ambientCG (Lennart Demes) | CC0 1.0 | als Maske verwendet |
| cockpit.glb: Fingerabdrücke auf den Scheiben | https://ambientcg.com/view?id=Fingerprints002 | ambientCG (Lennart Demes) | CC0 1.0 | als Maske verwendet |
| cockpit.glb: Gewebe von Gurten, Taschen, Blendschutz | https://ambientcg.com/view?id=Fabric030 | ambientCG (Lennart Demes) | CC0 1.0 | entfärbt, skaliert, eingefärbt |
| cockpit.glb: Wandbespannung | https://ambientcg.com/view?id=Fabric048 | ambientCG (Lennart Demes) | CC0 1.0 | entfärbt, skaliert, eingefärbt |
| Beschriftungen in den Texturen | https://github.com/google/fonts/tree/main/ofl/barlowcondensed | Jeremy Tribby (The Barlow Project Authors) | SIL OFL 1.1 | in Bitmaps gerendert, Schriftdatei nicht enthalten |
| Beschriftungen in den Texturen, Schrift der Bildschirme | https://github.com/google/fonts/tree/main/ofl/b612mono | The B612 Project Authors (Airbus, ENAC, Intactile Design) | SIL OFL 1.1 | in Bitmaps gerendert; Webschrift über @fontsource/b612-mono (siehe ui.md) |

Nur als Bildvergleich benutzt, nicht enthalten: NASA-Fotos jsc2011e067676, s135e007350, KSC-04pd1563, jsc2022e044162, jsc2022e044163, jsc2022e044165 (images.nasa.gov) und ein Foto des Shuttle-Cockpits (Wikimedia Commons).

Nur als Werkzeug beim Bauen benutzt: xatlas (MIT), Blender (GPL), glTF-Transform (MIT), meshoptimizer (MIT).
`;export{e as default};