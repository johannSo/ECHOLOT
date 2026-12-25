var e=`# Credits: sky, planet maps, surfaces, typefaces, reference photos

All scripts: \`tools/geo_sky/\` (reproducible, own work).

| File | Source | Author | Licence | Changes |
|---|---|---|---|---|
| public/assets/sky/stars.bin, stars.json | https://heasarc.gsfc.nasa.gov/W3Browse/all/hipparcos.html (Hipparcos, ESA SP-1200) | ESA / HEASARC | free to use with attribution | proper motion advanced to 2080, ecliptic axes, colour from B-V, limit 7.6 mag |
| Star names in stars.json | https://www.iau.org/public/themes/naming_stars/ (IAU Catalog of Star Names) | IAU WGSN | CC BY 4.0 | selection of the brightest stars |
| public/assets/sky/milkyway.webp | https://svs.gsfc.nasa.gov/4851 (Deep Star Maps 2020) | NASA/Goddard Space Flight Center Scientific Visualization Studio, Ernie Wright; Gaia DR2: ESA/Gaia/DPAC | Public domain (NASA) | reprojected to the ecliptic, bright stars excluded, tonal values scaled |
| public/assets/bodies/earth/day.ktx2 | https://visibleearth.nasa.gov/collection/1484/blue-marble (Blue Marble Next Generation) | NASA Earth Observatory, Reto Stöckli | Public domain (NASA) | ocean smoothed, 8192 px, Basis ETC1S |
| public/assets/bodies/earth/night.webp | https://gibs.earthdata.nasa.gov (VIIRS Black Marble 2016) | NASA Earth Observatory / Suomi NPP VIIRS | Public domain (NASA) | background removed, light colour |
| public/assets/bodies/earth/water.webp | https://gibs.earthdata.nasa.gov (MODIS Water Mask) | NASA GIBS / MODIS | Public domain (NASA) | single-channel mask, 4096 px |
| public/assets/bodies/earth/clouds.ktx2 | https://www.solarsystemscope.com/textures/ | Solar System Scope (INOVE) | CC BY 4.0 | artefacts cleaned up, single channel, Basis ETC1S |
| public/assets/bodies/earth/height_i16_2048x1024.bin.gz | https://www.ncei.noaa.gov/products/etopo-global-relief-model (ETOPO 2022) | NOAA NCEI | Public domain | area-averaged, Int16, gzip |
| public/assets/bodies/venus/*.webp | https://www.solarsystemscope.com/textures/ (Venus Atmosphere) | Solar System Scope (INOVE) | CC BY 4.0 | high-pass, single channel; visible colour recalculated |
| public/assets/bodies/jupiter/* | https://photojournal.jpl.nasa.gov/catalog/PIA07782 | NASA/JPL/Space Science Institute | Public domain (NASA) | natural colour correction, poles synthetic, fine structure aligned with the flow |
| public/assets/bodies/saturn/color.webp | https://www.solarsystemscope.com/textures/ and https://archive.stsci.edu/hlsp/opal (OPAL 2019) | Solar System Scope (INOVE); NASA/ESA/STScI, A. Simon, M. H. Wong | CC BY 4.0; Public domain | zonal colour profile, band structure from OPAL, hexagon modelled |
| public/assets/bodies/saturn/rings*.png, rings_tau.f32.bin | https://pds-rings.seti.org (Cassini UVIS HSP, COUVIS_8001); PIA08389, PIA11142 (photojournal.jpl.nasa.gov) | NASA/JPL/University of Colorado/Space Science Institute | Public domain (NASA) | radial profiles combined |
| public/assets/bodies/uranus/*, neptune/* | Own work. Colours after Irwin et al. 2024 (MNRAS 527), ring radii from the scientific literature | ECHOLOT | own work | procedural |
| public/assets/bodies/sun/photosphere.webp, faculae.webp | http://jsoc.stanford.edu/data/hmi/synoptic/ (HMI, Carrington rotation 2149) | NASA/SDO, HMI Science Team | Public domain (NASA) | sunspots and faculae derived from the magnetogram |
| public/assets/bodies/sun/granulation.webp | Own work | ECHOLOT | own work | procedural |
| public/assets/surface/* (source of each set in surface/manifest.json) | https://ambientcg.com (Rock061, Rock050, Ground055S, Ground022) | ambientCG, Lennart Demes | CC0 1.0 | neutralised, repacked |
| public/assets/surface/* (remaining sets) | Own work | ECHOLOT | own work | procedural |
| public/assets/fonts/barlow*.woff2 | https://github.com/jpt/barlow (via @fontsource) | The Barlow Project Authors | SIL OFL 1.1 | none |
| public/assets/fonts/b612-mono*.woff2 | https://github.com/polarsys/b612 (via @fontsource) | The B612 Project Authors | SIL OFL 1.1 | none |
| docs/reference/*.jpg (not part of the game) | listed individually in docs/reference/INDEX.md | listed individually in docs/reference/INDEX.md | Public domain (NASA) or CC BY, see INDEX.md | reduced in size |
`;export{e as default};