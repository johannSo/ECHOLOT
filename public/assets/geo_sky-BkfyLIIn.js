var e=`# Credits: Himmel, Planetenkarten, Oberflächen, Schriften, Referenzfotos

Alle Skripte: \`tools/geo_sky/\` (reproduzierbar, eigene Arbeit).

| Datei | Quelle | Autor | Lizenz | Änderungen |
|---|---|---|---|---|
| public/assets/sky/stars.bin, stars.json | https://heasarc.gsfc.nasa.gov/W3Browse/all/hipparcos.html (Hipparcos, ESA SP-1200) | ESA / HEASARC | frei nutzbar mit Quellenangabe | Eigenbewegung auf 2080, Ekliptik-Achsen, Farbe aus B-V, Grenze 7.6 mag |
| Sternnamen in stars.json | https://www.iau.org/public/themes/naming_stars/ (IAU Catalog of Star Names) | IAU WGSN | CC BY 4.0 | Auswahl der hellsten Sterne |
| public/assets/sky/milkyway.webp | https://svs.gsfc.nasa.gov/4851 (Deep Star Maps 2020) | NASA/Goddard Space Flight Center Scientific Visualization Studio, Ernie Wright; Gaia DR2: ESA/Gaia/DPAC | Public domain (NASA) | Nach Ekliptik umprojiziert, helle Sterne ausgeschlossen, Tonwerte skaliert |
| public/assets/bodies/earth/day.ktx2 | https://visibleearth.nasa.gov/collection/1484/blue-marble (Blue Marble Next Generation) | NASA Earth Observatory, Reto Stöckli | Public domain (NASA) | Ozean geglättet, 8192 px, Basis ETC1S |
| public/assets/bodies/earth/night.webp | https://gibs.earthdata.nasa.gov (VIIRS Black Marble 2016) | NASA Earth Observatory / Suomi NPP VIIRS | Public domain (NASA) | Hintergrund entfernt, Lichtfarbe |
| public/assets/bodies/earth/water.webp | https://gibs.earthdata.nasa.gov (MODIS Water Mask) | NASA GIBS / MODIS | Public domain (NASA) | Einkanalmaske, 4096 px |
| public/assets/bodies/earth/clouds.ktx2 | https://www.solarsystemscope.com/textures/ | Solar System Scope (INOVE) | CC BY 4.0 | Artefakte bereinigt, einkanalig, Basis ETC1S |
| public/assets/bodies/earth/height_i16_2048x1024.bin.gz | https://www.ncei.noaa.gov/products/etopo-global-relief-model (ETOPO 2022) | NOAA NCEI | Public domain | Flächengemittelt, Int16, gzip |
| public/assets/bodies/venus/*.webp | https://www.solarsystemscope.com/textures/ (Venus Atmosphere) | Solar System Scope (INOVE) | CC BY 4.0 | Hochpass, einkanalig; sichtbare Farbe neu berechnet |
| public/assets/bodies/jupiter/* | https://photojournal.jpl.nasa.gov/catalog/PIA07782 | NASA/JPL/Space Science Institute | Public domain (NASA) | Naturfarbkorrektur, Pole synthetisch, strömungsgerichtete Feinstruktur |
| public/assets/bodies/saturn/color.webp | https://www.solarsystemscope.com/textures/ und https://archive.stsci.edu/hlsp/opal (OPAL 2019) | Solar System Scope (INOVE); NASA/ESA/STScI, A. Simon, M. H. Wong | CC BY 4.0; Public domain | Zonales Farbprofil, Bandstruktur aus OPAL, Sechseck modelliert |
| public/assets/bodies/saturn/rings*.png, rings_tau.f32.bin | https://pds-rings.seti.org (Cassini UVIS HSP, COUVIS_8001); PIA08389, PIA11142 (photojournal.jpl.nasa.gov) | NASA/JPL/University of Colorado/Space Science Institute | Public domain (NASA) | Radialprofile zusammengesetzt |
| public/assets/bodies/uranus/*, neptune/* | Eigene Arbeit. Farben nach Irwin et al. 2024 (MNRAS 527), Ringradien aus Fachliteratur | ECHOLOT | eigene Arbeit | prozedural |
| public/assets/bodies/sun/photosphere.webp, faculae.webp | http://jsoc.stanford.edu/data/hmi/synoptic/ (HMI, Carrington-Rotation 2149) | NASA/SDO, HMI Science Team | Public domain (NASA) | Flecken und Fackeln aus Magnetogramm abgeleitet |
| public/assets/bodies/sun/granulation.webp | Eigene Arbeit | ECHOLOT | eigene Arbeit | prozedural |
| public/assets/surface/* (Quelle je Satz in surface/manifest.json) | https://ambientcg.com (Rock061, Rock050, Ground055S, Ground022) | ambientCG, Lennart Demes | CC0 1.0 | neutralisiert, neu gepackt |
| public/assets/surface/* (übrige Sätze) | Eigene Arbeit | ECHOLOT | eigene Arbeit | prozedural |
| public/assets/fonts/barlow*.woff2 | https://github.com/jpt/barlow (über @fontsource) | The Barlow Project Authors | SIL OFL 1.1 | keine |
| public/assets/fonts/b612-mono*.woff2 | https://github.com/polarsys/b612 (über @fontsource) | The B612 Project Authors | SIL OFL 1.1 | keine |
| docs/reference/*.jpg (nicht Teil des Spiels) | einzeln in docs/reference/INDEX.md | einzeln in docs/reference/INDEX.md | Public domain (NASA) oder CC BY, siehe INDEX.md | verkleinert |
`;export{e as default};