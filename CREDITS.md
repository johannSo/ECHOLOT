# Quellen und Lizenzen

Alles, was ECHOLOT ausliefert, mit Herkunft und Lizenz. Eigene Modelle, Texturen, Musik und Geräusche sind mit den Skripten in `tools/` erzeugt.
Die Sprachausgabe ist KI-erzeugt; keine reale Person wurde geklont. Marken, Logos und Abzeichen echter Organisationen kommen nicht vor.
Die Nennung von NASA, ESA, USGS und anderen bedeutet keine Unterstützung durch diese Einrichtungen.

Software im Spiel: three.js (MIT), three-mesh-bvh (MIT), Basis-Universal-Transcoder (Apache-2.0), meshoptimizer-Decoder (MIT). Schriften: Barlow, Barlow Condensed, B612 Mono (SIL OFL 1.1).

---

## Credits: feste Himmelskörper (Karten, Höhen, Landeplätze)

Alle Pfade unter `public/assets/bodies/`. Eigene Skripte: `tools/geo_rocky/` (Eingabedaten lädt `fetch.sh`). Kürzel "…" = gleiche Basisadresse wie davor.
`manifest.json` ist eigene Arbeit. Die Körperdateien `<id>/color_lo.webp` sind von `tools/terrain/color_lo.py` verkleinerte Fassungen derselben Karten.

| Datei | Quelle | Autor | Lizenz | Änderungen |
|---|---|---|---|---|
| `moon/color.ktx2`, `height.bin` | https://assets.science.nasa.gov/content/dam/science/cds/svs/a000000/a004700/a004720/lroc_color_poles_8k.tif, …/lroc_color_16bit_srgb_8k.tif (CGI Moon Kit); https://pds-geosciences.wustl.edu/lro/lro-l-lola-3-rdr-v1/lrolol_1xxx/data/lola_gdr/cylindrical/img/ldem_16.img | NASA/GSFC/Arizona State University, SVS (Ernie Wright); LOLA Science Team | Public Domain (US-Regierung, NASA/USGS) | auf Albedo und natürliche Farbe umgerechnet; Höhen auf 4096x2048 gemittelt, 5-m-Stufen |
| `moon/site_daedalus.bin` | https://asc-pds-services.s3.us-west-2.amazonaws.com/mosaic/LolaKaguya_Topo/Lunar_LRO_LOLAKaguya_DEMmerge_60N60S_512ppd.tif (SLDEM2015) | LOLA- und Kaguya-Teams (NASA, JAXA), Barker et al. 2016 | USGS-Katalog: "Access Constraints: public domain", bitte Autoren nennen | entstreift, lokale Tangentialebene, Krater < 250 m statistisch ergänzt |
| `mercury/color.ktx2`, `height.bin`, `site_raditladi.bin` | https://asc-pds-services.s3.us-west-2.amazonaws.com/mosaic/Mercury_MESSENGER_MDIS_Basemap_MD3Color_Mosaic_Global_665m.tif, …Mercury_Messenger_USGS_DEM_Global_665m_v2.tif, …Mercury_MESSENGER_MDIS_Basemap_BDR_Mosaic_Global_166m.tif | NASA/Johns Hopkins APL/Carnegie Institution; USGS (Becker et al. 2016) | USGS-Katalog: "Access Constraints: None", bitte Autoren nennen | Falschfarbe auf Naturton reduziert; Inset mit Photoklinometrie verfeinert |
| `mars/color.ktx2`, `height.bin` | https://asc-pds-services.s3.us-west-2.amazonaws.com/mosaic/Mars_MGS_TES_Albedo_mosaic_global_7410m.tif, …Mars_Viking_ClrMosaic_global_925m.tif; https://pds-geosciences.wustl.edu/mgs/mgs-m-mola-5-megdr-l3-v1/mgsl_300x/meg016/megt90n000eb.img | NASA/JPL, Arizona State University (TES), USGS (Viking MDIM), MOLA Science Team | Public Domain (US-Regierung, NASA/USGS); Viking/TES: NASA-Missionsdaten, frei verteilt durch USGS Astrogeology; Lizenzfeld der Katalogseite nicht eingesehen | TES-Albedo als Grundlage, entschattetes Viking-Detail, neu eingefärbt |
| `mars/site_candor.bin` | https://pds-geosciences.wustl.edu/mgs/mgs-m-mola-5-megdr-l3-v1/mgsl_300x/meg128/megt00n270hb.img; https://murray-lab.caltech.edu/CTX/V01/tiles/MurrayLab_GlobalCTXMosaic_V01_E-072_N-08.zip | MOLA Science Team; NASA/JPL/MSSS; The Murray Lab, Caltech (Dickson et al. 2024, Earth and Space Science) | MOLA: Public Domain (US-Regierung, NASA/USGS). CTX-Rohdaten: Public Domain (NASA PDS); das Mosaik ist frei veröffentlicht mit Bitte um Zitat, eine formale Lizenz nennt die Seite nicht | kein Bild ausgeliefert: aus dem CTX-Mosaik wurde nur Höhendetail abgeleitet (Photoklinometrie), Grundform MOLA |
| `io/color.ktx2`, `height.bin` | https://asc-pds-services.s3.us-west-2.amazonaws.com/mosaic/Io_Galileo_SSI_Global_Mosaic_1km.tif, …Io_GalileoSSI-Voyager_Global_Mosaic_ClrMerge_1km.tif | NASA/JPL/University of Arizona, USGS | USGS-Katalog: "Access Constraints: public domain", bitte Autoren nennen | Farbe auf Naturton neu gewichtet; Photoklinometrie, 15 Berge nach veröffentlichter Lage und Höhe modelliert |
| `europa/color.ktx2`, `height.bin`, `site_conamara.bin` | https://asc-pds-services.s3.us-west-2.amazonaws.com/mosaic/Europa_Voyager_GalileoSSI_global_mosaic_500m.tif; …Europa/Europa_mosaics/Europa_Mosaics_Equirectangular.zip (E6ESBRTPLN01) | NASA/JPL/University of Arizona, USGS (Bland et al. 2021) | USGS-Katalog: "Access Constraints: None", bitte Autoren nennen (Globalmosaik); Detailmosaik: NASA-Missionsdaten, frei verteilt durch USGS Astrogeology; Lizenzfeld der Katalogseite nicht eingesehen | eingefärbt, Lücken an den Polen synthetisiert, Photoklinometrie |
| `ganymede/color.ktx2`, `height.bin` | https://asc-pds-services.s3.us-west-2.amazonaws.com/mosaic/Ganymede_Voyager_GalileoSSI_global_mosaic_1km.tif, …Ganymede_Voyager_GalileoSSI_Global_ClrMosaic_1435m.tif | NASA/JPL, USGS | USGS-Katalog: "Access Constraints: public domain", bitte Autoren nennen | Farbe gedämpft, Bildkanten entfernt, Photoklinometrie |
| `callisto/color.ktx2`, `height.bin` | https://asc-pds-services.s3.us-west-2.amazonaws.com/mosaic/Callisto_Voyager_GalileoSSI_global_mosaic_1km.tif | NASA/JPL, USGS | NASA-Missionsdaten, frei verteilt durch USGS Astrogeology; Lizenzfeld der Katalogseite nicht eingesehen | eingefärbt, Lücken synthetisiert, Photoklinometrie |
| `titan/color.ktx2`, `height.bin`, `sea.webp`, `site_ligeia.bin` | https://asc-pds-services.s3.us-west-2.amazonaws.com/mosaic/Titan_ISS_P19658_Mosaic_Global_4km.tif, …Titan_SAR_HiSAR_MosaicThru_T104p_Jan2015_clon0_128ppd.tif; https://asc-astropedia.s3.us-west-2.amazonaws.com/Titan/Cassini/GTDR/gtdr-data.zip | NASA/JPL/Space Science Institute (ISS); NASA/JPL/ASI Cassini RADAR Team; GTDR: H. Zebker, Stanford University; USGS | USGS-Katalog: "Access Constraints: None", bitte Autoren nennen (SAR); ISS und GTDR (PDS-Datensatz CO-SSA-RADAR-5-GTDR-V1.0): NASA-Missionsdaten, frei verteilt durch USGS Astrogeology; Lizenzfeld der Katalogseite nicht eingesehen | Bildkanten im Gradientenraum entfernt, Tönung nach Huygens/DISR; Seen aus SAR; Höhen tiefpassgefiltert, feine Hügel modelliert |
| `enceladus/color.ktx2`, `height.bin`, `site_damascus.bin` | https://asc-astropedia.s3.us-west-2.amazonaws.com/Enceladus/Cassini/Enceladus_Cassini_DEM_global_200m_schenk2024.tif, …Enceladus_Cassini_mosaic_global_100m_schenk2024.tif; Farbe: https://images-assets.nasa.gov/image/PIA18435/PIA18435~orig.jpg | P. Schenk (Lunar and Planetary Institute) 2024, NASA/JPL/Space Science Institute, USGS | USGS-Katalog: "Access Constraints: None", bitte Autoren nennen | Polrauschen ersetzt, Tigerstreifen-Querschnitt modelliert |
| `mimas/*`, `tethys/*`, `dione/*`, `rhea/*`, `iapetus/*` | https://asc-pds-services.s3.us-west-2.amazonaws.com/mosaic/Tethys_Cassini_mosaic_global_293m.tif, …Dione_Cassini_Voyager_mosaic_global_154m.tif, …Rhea_Cassini_Voyager_mosaic_global_417m.tif, …Iapetus_Cassini_Voyager_mosaic_global_783m.tif; https://images-assets.nasa.gov/image/<PIA>/<PIA>~orig.jpg mit PIA17214 (Mimas), PIA18434 bis PIA18439 (Farbe) | NASA/JPL-Caltech/Space Science Institute, Lunar and Planetary Institute (P. Schenk), USGS | USGS-Katalog: "Access Constraints: public domain", bitte Autoren nennen; Photojournal: Public Domain (US-Regierung, NASA/USGS) | IR/Grün/UV-Komposite auf Naturfarbe reduziert, Photoklinometrie, große Becken nach Literaturwerten modelliert |
| `miranda/color.ktx2`, `height.bin`, `site_verona.bin` | https://asc-planetarynames-data.s3.us-west-2.amazonaws.com/miranda_I-1920_300dpi.pdf; https://images-assets.nasa.gov/image/PIA01490/PIA01490~orig.jpg | USGS (Karte I-1920); NASA/JPL | Public Domain (US-Regierung, NASA/USGS) | Scan entzerrt, mit PIA01490 verschmolzen, Norden synthetisch, Verona Rupes modelliert |
| `ariel/*`, `umbriel/*`, `titania/*`, `oberon/*` | https://asc-planetarynames-data.s3.us-west-2.amazonaws.com/ariel_I-1920_300dpi.pdf, …umbriel_titania_oberon_I-1920_300dpi.pdf, …{UMBRIEL,TITANIA,OBERON}_nomenclature_center_pts.kmz | USGS (Karte I-1920), IAU/USGS Gazetteer of Planetary Nomenclature; NASA/JPL (Voyager 2) | Public Domain (US-Regierung, NASA/USGS) | Gradnetz entfernt, entzerrt, Norden synthetisch; benannte Krater nach IAU-Position und -Durchmesser modelliert |
| `triton/color.ktx2`, `height.bin`, `site_southcap.bin` | https://asc-pds-services.s3.us-west-2.amazonaws.com/mosaic/Triton_Voyager2_ClrMosaic_GlobalFill_600m.tif | NASA/JPL, Lunar and Planetary Institute (P. Schenk), USGS | USGS-Katalog: "Access Constraints: public domain", bitte Autoren nennen | Farbe gedämpft, Lücken synthetisiert; Inset modelliert |
| `pluto/*`, `charon/*` | https://asc-pds-services.s3.us-west-2.amazonaws.com/mosaic/{Pluto,Charon}_NewHorizons_Global_DEM_300m_Jul2017_16bit.tif, …{Pluto,Charon}_NewHorizons_Global_Mosaic_300m_Jul2017_8bit.tif | NASA/Johns Hopkins APL/Southwest Research Institute, Lunar and Planetary Institute (Schenk et al. 2018), USGS | USGS-Katalog: "Access Constraints: None", bitte Autoren nennen | nach Albedo eingefärbt; Süden (Polarnacht) synthetisch |
| `ceres/color.ktx2`, `height.bin` | https://asc-pds-services.s3.us-west-2.amazonaws.com/mosaic/Ceres_Dawn_FC_DLR_global_20ppd_Oct2015.tif, …Ceres_Dawn_FC_HAMO_DTM_DLR_Global_60ppd_Oct2016.tif | NASA/JPL-Caltech/UCLA/MPS/DLR/IDA (Preusker, Roatsch et al.), USGS | NASA-Missionsdaten, frei verteilt durch USGS Astrogeology; Lizenzfeld der Katalogseite nicht eingesehen | mit dem Geländemodell entschattet, leicht getönt |
| `phobos/color.ktx2`, `height.bin` | https://asc-pds-services.s3.us-west-2.amazonaws.com/mosaic/Phobos_Viking_Mosaic_40ppd_DLRcontrol.tif, …Phobos_ME_HRSC_DEM_Global_2ppd.tif | NASA/JPL (Viking), DLR (Kontrollnetz), Mars-Express-HRSC-DEM: Wählisch et al. 2010, Willner et al.; USGS | USGS-Katalog: "Access Constraints: public domain", bitte Autoren nennen | entschattet, eingefärbt, Detail aus Photoklinometrie |
| `deimos/*` | Eigene Arbeit, Vergleichsfoto PIA11826 (HiRISE) | ECHOLOT | eigene Arbeit | vollständig prozedural |

### Bewusst nicht verwendet

- HRSC/MOLA-Blend des Mars (Lizenz CC BY-SA 3.0 IGO): Das Candor-Gelände beruht deshalb nur auf MOLA und CTX.
- Titan-Topographie von Corlies et al. 2017: Dort war keine Lizenz angegeben, stattdessen dient der PDS-Datensatz GTDR.
- Geländemodelle hinter einer Browserprüfung (Triton nach Schenk 2021, Formmodelle der Saturnmonde): nicht abgerufen.

### Was erfunden oder ergänzt ist

- Echte Geländemodelle: Mond, Merkur, Mars, Enceladus, Titan (grob), Pluto, Charon, Ceres, Phobos.
- Höhen aus der Helligkeit der Fotos geschätzt (Photoklinometrie, Lage der Formen echt, Höhe der Formen Schätzwert): Io, Europa, Ganymed, Kallisto, Triton, Mimas, Tethys, Dione, Rhea, Iapetus, Miranda, Ariel, Umbriel, Titania, Oberon.
- Synthetisch gefüllt: Nordhälfte der Uranusmonde und von Triton, Süden von Pluto und Charon, Pollücken der Galileischen Monde; Deimos vollständig.
- Naturfarben sind Näherungen nach veröffentlichten Spektren und Fotos, keine kalibrierten Messungen.

---

## Credits: Himmel, Planetenkarten, Oberflächen, Schriften, Referenzfotos

Alle Skripte: `tools/geo_sky/` (reproduzierbar, eigene Arbeit).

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

---

## Credits – Wolken- und Strömungstexturen (gas)

Eigene Arbeit, prozedural erzeugt mit `tools/gas/tiles.py`; keine fremden Bilder übernommen. Die Planetenkarten stehen in `geo_sky.md`.

| Datei | Quelle | Autor | Lizenz | Änderungen |
|---|---|---|---|---|
| `public/assets/gas/turb.webp` | eigene 2D-Turbulenzsimulation (Navier-Stokes) | ECHOLOT-Projekt | Projektlizenz | – |
| `public/assets/gas/clouds.webp` | eigenes Zell- und Spektralrauschen | ECHOLOT-Projekt | Projektlizenz | – |
| `public/assets/gas/noise128.bin.gz` | eigenes Perlin-Worley-Volumen | ECHOLOT-Projekt | Projektlizenz | – |

---

## Credits – Raumschiff „Kormoran" (ship)

Geometrie, Texturen, Beschriftung, Emblem und Animation sind vollständig eigene Arbeit, prozedural erzeugt mit den Skripten in `tools/ship/`. Es wurden keine fremden Modelle oder Fototexturen übernommen.

| Datei | Quelle | Autor | Lizenz | Änderungen |
|---|---|---|---|---|
| `public/assets/ship/ship.glb` | eigene Arbeit (`tools/ship/`) | ECHOLOT-Projekt | Projektlizenz | – |
| `public/assets/ship/ship_lod1.glb` | eigene Arbeit, aus `ship.glb` reduziert | ECHOLOT-Projekt | Projektlizenz | – |
| `tools/ship/kormoran.blend`, `tools/ship/canopy.json` | eigene Arbeit | ECHOLOT-Projekt | Projektlizenz | – |
| Beschriftungen in der Textur (gerastert, Schriftdatei wird nicht ausgeliefert) | Barlow Condensed SemiBold, https://github.com/google/fonts/tree/main/ofl/barlowcondensed | Jeremy Tribby (The Barlow Project Authors) | SIL OFL 1.1 | als Pixel in den Hüllenatlas gezeichnet, Abnutzung ergänzt |

### Nur als Anschauungsreferenz betrachtet (nicht ausgeliefert, nichts daraus kopiert)

| Bild | Quelle | Autor | Lizenz | Verwendung |
|---|---|---|---|---|
| ISS028-E-015671 (Atlantis, Bugkappe und Kacheln, R-Bar-Manöver) | https://images.nasa.gov/details/iss028e015671 | NASA | gemeinfrei (US-Regierung) | Vergleich Kacheln, Steuerdüsen, Bugkappe |
| ISS013-E-48789, ISS013-E-48792 (Discovery, STS-121) | https://images.nasa.gov/details/iss013e48789 | NASA | gemeinfrei | Vergleich Schwarz-Weiß-Aufteilung |
| KSC-2011-6382, KSC-2009-2393 (Orbiter-Unterseite) | https://images.nasa.gov/details/KSC-2011-6382 | NASA/KSC | gemeinfrei | Vergleich Bauchkacheln, Fahrwerksklappen |
| KSC-2011-2178 u. a. (Haupttriebwerke am Orbiter) | https://images.nasa.gov/details/KSC-2011-2178 | NASA/KSC | gemeinfrei | Vergleich Triebwerke |
| AS11-40-5917 (Landeteller der Apollo-11-Fähre) | https://images.nasa.gov/details/as11-40-5917 | NASA | gemeinfrei | Vergleich Fahrwerk, Folie, Staub |
| AS09-21-3199 (Mondfähre im All) | https://images.nasa.gov/details/as9-21-3199 | NASA | gemeinfrei | Vergleich Fahrwerk |
| KSC-20240520-PH-SNS01_0003 (Dream Chaser) | https://images.nasa.gov/details/KSC-20240520-PH-SNS01_0003 | NASA/KSC | gemeinfrei | Vergleich Rumpfform |

---

## Credits: Cockpit der Kormoran (`public/assets/ship/cockpit.glb`)

Modell, Beschriftungen, Atlanten und Lichtkarte entstehen reproduzierbar mit `tools/cockpit/make.sh`. Keine echten Logos.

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

---

## Credits: Astronautin/Astronaut Mika, Raumanzug, Handscanner (`public/assets/astronaut/`)

Alle Dateien entstehen reproduzierbar mit `tools/astronaut/` (Python, C, Node). Anzug, Helm, Tornister, Scanner, Falten (eigene Stoffsimulation), sämtliche Texturen inklusive Haut und Augen, alle Embleme und alle Bewegungen sind eigene Arbeit. Keine echten Logos.

| Datei | Quelle (URL) | Autor | Lizenz | Änderungen |
|---|---|---|---|---|
| astronaut.glb, astronaut_lod1.glb (Kopfform, Mimik-Ziele) | https://github.com/ICT-VGL/ICT-FaceKit (ICT FaceKit Light: Neutralgesicht, Identitäts- und Mimikformen) | USC Institute for Creative Technologies | MIT (Text unten) | Eigene Mischung mehrerer Identitätsformen, Proportionen und Asymmetrie angepasst, beschnitten, auf drei Morph-Ziele (blink, brow, mouth_open) zusammengefasst, neue Texturen |
| astronaut.glb, astronaut_lod1.glb, astronaut_fp.glb (Handform unter dem Handschuh) | https://github.com/makehumancommunity/mpfb2 (MakeHuman-Grundnetz base.obj) | MakeHuman Community | CC0 | Nur die Hand, zu einem Druckhandschuh aufgeweitet, neu gewichtet, neue UVs und Texturen |
| Beschriftungen in den Texturen (Anzug, Scanner, Anzeigen) | https://github.com/google/fonts/tree/main/ofl/barlowcondensed | Jeremy Tribby (The Barlow Project Authors) | SIL OFL 1.1 | In Bitmaps gerendert, Schriftdatei nicht enthalten |
| Beschriftungen auf den Anzeigen | https://github.com/google/fonts/tree/main/ofl/b612mono | The B612 Project Authors (Airbus, ENAC, Intactile Design) | SIL OFL 1.1 | In Bitmaps gerendert, Schriftdatei nicht enthalten |
| Übrige Geometrie und Texturen in astronaut*.glb, scanner.glb, clips.json | tools/astronaut/ | Projekt ECHOLOT | eigene Arbeit | im Code erzeugt |

Referenzfotos, nur zum Vergleich angesehen und nicht ausgeliefert: NASA Image and Video Library (https://images.nasa.gov), Aufnahmen von AxEMU und xEMU sowie Apollo 16 (AS16-113-18339) und Apollo 17 (AS17-147-22526).

Werkzeuge: Blender (bpy), numpy, scipy, Pillow, gltf-transform, meshoptimizer, sharp, Three.js, Playwright.

### Lizenztext ICT FaceKit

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

---

## Credits: Kreaturen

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

---

## Quellen und Lizenzen – Requisiten (`public/assets/props/`)

Alle Modelle, die hier nicht mit einer Quelle genannt sind, wurden für ECHOLOT im Code erzeugt (Blender/Python, `tools/props/`). Keine echten Logos.

| Datei | Quelle | Urheber | Lizenz | Änderungen |
|---|---|---|---|---|
| rocks_lunar.glb (rock_0–3, 7) | https://ares.jsc.nasa.gov/astromaterials3d/ – Apollo-Proben 12019,0 · 14316,0 · 14321,1404 · 67016,2 · 60639,0 | NASA Johnson Space Center, Astromaterials 3D (E. H. Blumenfeld u. a.) | Public Domain (NASA) | auf 1 m skaliert, neu vernetzt, Farbe an Mondalbedo angeglichen, Staubschicht, Normal/AO/Farbe neu gebacken |
| rocks_lunar.glb (rock_4–6) | https://polyhaven.com/a/moon_rock_02 · moon_rock_07 · moon_rock_06 | Rico Cilliers, Greg Zaal, Jenelle van Heerden (Poly Haven) | CC0 | wie oben |
| rocks_basalt.glb | NASA Astromaterials 3D: 15016,0 · 15556,0 · 70017,8 · 70175,0 · 12019,0; https://polyhaven.com/a/namaqualand_boulder_05 · boulder_01 | NASA JSC; Jenelle van Heerden, Dario Barresi, Rico Cilliers | Public Domain; CC0 | neu eingefärbt (dunkler Basalt), neu gebacken |
| rocks_mars.glb | https://polyhaven.com/a/boulder_01 · namaqualand_boulder_03/04/05/06 · moon_rock_01 · rock_07; NASA Astromaterials 3D: 70017,8 | Rico Cilliers, Jenelle van Heerden, Dario Barresi, Greg Zaal; NASA JSC | CC0; Public Domain | Marsfarben, Flugstaub, Schichtung, neu gebacken |
| rocks_ice.glb | NASA Astromaterials 3D: 14321,1404 · 60639,0 · 67016,2; https://polyhaven.com/a/boulder_01 · moon_rock_03 · moon_rock_05 · namaqualand_boulder_06 | NASA JSC; Poly-Haven-Autoren wie oben | Public Domain; CC0 | nur Form verwendet, Eismaterial eigen |
| titan_cobbles.glb, ice_blocks_chaos.glb | im Code erzeugt | ECHOLOT | eigen | – |
| mars_overhang.glb | Texturen https://polyhaven.com/a/cliff_side · sandstone_cracks · red_sand; Hangschutt aus namaqualand_boulder_03/04/06, boulder_01, moon_rock_01 | Poly Haven: cliff_side (James Ray Cock, Jenelle van Heerden, Dario Barresi), sandstone_cracks (Rob Tuytel), red_sand (Rohit Seervi); Felsen wie oben | CC0 | Farbe auf Marsgestein umgesetzt; Geometrie eigen |
| enc_crevice.glb, ice_ceiling_a/b.glb | Detail aus https://ambientcg.com/view?id=Ice003, Reif aus https://polyhaven.com/a/snow_02 | Lennart Demes (ambientCG); Poly Haven (Rob Tuytel) | CC0 | in eigene Eistextur eingerechnet; Geometrie eigen |
| nereus.glb | Kratzer https://ambientcg.com/view?id=Scratches003 | Lennart Demes (ambientCG) | CC0 | in Alterung eingerechnet; Modell eigen |
| daedalus_station.glb, dipole_antenna.glb, capsule.glb, capsule_interior.glb, knocker.glb, nereus_reef.glb, schuerfer.glb, horchposten.glb, rover_tracks_*.webp | im Code erzeugt | ECHOLOT | eigen | Schriften auf Schildern: Barlow Condensed, B612 Mono (SIL OFL 1.1), nur als Pixel |

Nur als Bildreferenz angesehen, nicht ausgeliefert: NASA Image Library (ALSEP Apollo 14/16, Murray Buttes/Curiosity, Apollo-17-Felsblöcke).

NASA stellt die Proben-Scans frei zur Verfügung; die Nennung bedeutet keine Unterstützung durch die NASA.

---

## Audio: Quellen und Lizenzen

Komposition, Arrangement, Klangsynthese und Mischung: eigens für ECHOLOT erstellt (`tools/audio/`). Keine Datei enthält fremde Musik.

### Verwendete Klangbibliotheken

| Bibliothek | Quelle | Urheber | Lizenz |
|---|---|---|---|
| VSCO 2 Community Edition | https://github.com/sgossner/VSCO-2-CE | Versilian Studios / Sam Gossner u. a. | CC0 1.0 |
| Versilian Community Sample Library | https://github.com/sgossner/VCSL | Versilian Studios und Beitragende | CC0 1.0 |
| University of Iowa Electronic Music Studios, Musical Instrument Samples | https://theremin.music.uiowa.edu/MIS.html | Lawrence Fritts, University of Iowa | frei verwendbar "for any projects, without restrictions" (Angabe der Projektseite) |
| USC "Red Library", "Gold Tape", Sunset Editorial | https://archive.org/details/Red_Library_Footsteps_1 (und Einzeldateien unten) | USC Cinematic Arts / Sunset Editorial, Archiv-Upload: Craig Smith | CC0 1.0 |
| Designer's Choice UCS Collection | https://archive.org/details/Designers-Choice-Collection-Ice (und Einzeldateien unten) | Nicholas A. Judy | CC0 1.0 |

### Musik (`public/assets/audio/music/`)

| Datei | Quell-URL | Urheber | Lizenz | Änderungen |
|---|---|---|---|---|
| menu.webm | https://theremin.music.uiowa.edu/MIS.html, https://github.com/sgossner/VCSL, https://github.com/sgossner/VSCO-2-CE | eigene Komposition; Einzeltöne: University of Iowa Electronic Music Studios, Musical Instrument Samples, Versilian Community Sample Library, VSCO 2 Community Edition | Einzeltöne: CC0 1.0, frei verwendbar "for any projects, without restrictions" | Einzeltöne gestimmt, neu gespielt, gemischt, mit Synthese ergänzt |
| orbit_earth.webm | https://theremin.music.uiowa.edu/MIS.html, https://github.com/sgossner/VCSL, https://github.com/sgossner/VSCO-2-CE | eigene Komposition; Einzeltöne: University of Iowa Electronic Music Studios, Musical Instrument Samples, Versilian Community Sample Library, VSCO 2 Community Edition | Einzeltöne: CC0 1.0, frei verwendbar "for any projects, without restrictions" | Einzeltöne gestimmt, neu gespielt, gemischt, mit Synthese ergänzt |
| cruise.webm, cruise_tension.webm | https://theremin.music.uiowa.edu/MIS.html, https://github.com/sgossner/VCSL, https://github.com/sgossner/VSCO-2-CE | eigene Komposition; Einzeltöne: University of Iowa Electronic Music Studios, Musical Instrument Samples, Versilian Community Sample Library, VSCO 2 Community Edition | Einzeltöne: CC0 1.0, frei verwendbar "for any projects, without restrictions" | Einzeltöne gestimmt, neu gespielt, gemischt, mit Synthese ergänzt |
| moon.webm | https://theremin.music.uiowa.edu/MIS.html, https://github.com/sgossner/VCSL, https://github.com/sgossner/VSCO-2-CE | eigene Komposition; Einzeltöne: University of Iowa Electronic Music Studios, Musical Instrument Samples, Versilian Community Sample Library, VSCO 2 Community Edition | Einzeltöne: CC0 1.0, frei verwendbar "for any projects, without restrictions" | Einzeltöne gestimmt, neu gespielt, gemischt, mit Synthese ergänzt |
| venus.webm | https://theremin.music.uiowa.edu/MIS.html, https://github.com/sgossner/VCSL, https://github.com/sgossner/VSCO-2-CE | eigene Komposition; Einzeltöne: University of Iowa Electronic Music Studios, Musical Instrument Samples, Versilian Community Sample Library, VSCO 2 Community Edition | Einzeltöne: CC0 1.0, frei verwendbar "for any projects, without restrictions" | Einzeltöne gestimmt, neu gespielt, gemischt, mit Synthese ergänzt |
| mars.webm | https://github.com/sgossner/VCSL, https://github.com/sgossner/VSCO-2-CE | eigene Komposition; Einzeltöne: Versilian Community Sample Library, VSCO 2 Community Edition | Einzeltöne: CC0 1.0 | Einzeltöne gestimmt, neu gespielt, gemischt, mit Synthese ergänzt |
| jupiter.webm | https://theremin.music.uiowa.edu/MIS.html, https://github.com/sgossner/VCSL, https://github.com/sgossner/VSCO-2-CE | eigene Komposition; Einzeltöne: University of Iowa Electronic Music Studios, Musical Instrument Samples, Versilian Community Sample Library, VSCO 2 Community Edition | Einzeltöne: CC0 1.0, frei verwendbar "for any projects, without restrictions" | Einzeltöne gestimmt, neu gespielt, gemischt, mit Synthese ergänzt |
| europa_surface.webm | https://theremin.music.uiowa.edu/MIS.html, https://github.com/sgossner/VCSL, https://github.com/sgossner/VSCO-2-CE | eigene Komposition; Einzeltöne: University of Iowa Electronic Music Studios, Musical Instrument Samples, Versilian Community Sample Library, VSCO 2 Community Edition | Einzeltöne: CC0 1.0, frei verwendbar "for any projects, without restrictions" | Einzeltöne gestimmt, neu gespielt, gemischt, mit Synthese ergänzt |
| europa_dive.webm, europa_dive_singer.webm | https://theremin.music.uiowa.edu/MIS.html, https://github.com/sgossner/VCSL, https://github.com/sgossner/VSCO-2-CE | eigene Komposition; Einzeltöne: University of Iowa Electronic Music Studios, Musical Instrument Samples, Versilian Community Sample Library, VSCO 2 Community Edition | Einzeltöne: CC0 1.0, frei verwendbar "for any projects, without restrictions" | Einzeltöne gestimmt, neu gespielt, gemischt, mit Synthese ergänzt |
| nereus_reveal.webm | https://theremin.music.uiowa.edu/MIS.html, https://github.com/sgossner/VCSL, https://github.com/sgossner/VSCO-2-CE | eigene Komposition; Einzeltöne: University of Iowa Electronic Music Studios, Musical Instrument Samples, Versilian Community Sample Library, VSCO 2 Community Edition | Einzeltöne: CC0 1.0, frei verwendbar "for any projects, without restrictions" | Einzeltöne gestimmt, neu gespielt, gemischt, mit Synthese ergänzt |
| saturn_enceladus.webm | https://theremin.music.uiowa.edu/MIS.html, https://github.com/sgossner/VCSL, https://github.com/sgossner/VSCO-2-CE | eigene Komposition; Einzeltöne: University of Iowa Electronic Music Studios, Musical Instrument Samples, Versilian Community Sample Library, VSCO 2 Community Edition | Einzeltöne: CC0 1.0, frei verwendbar "for any projects, without restrictions" | Einzeltöne gestimmt, neu gespielt, gemischt, mit Synthese ergänzt |
| titan.webm | https://github.com/sgossner/VCSL, https://github.com/sgossner/VSCO-2-CE | eigene Komposition; Einzeltöne: Versilian Community Sample Library, VSCO 2 Community Edition | Einzeltöne: CC0 1.0 | Einzeltöne gestimmt, neu gespielt, gemischt, mit Synthese ergänzt |
| uranus_silence.webm | https://theremin.music.uiowa.edu/MIS.html, https://github.com/sgossner/VCSL, https://github.com/sgossner/VSCO-2-CE | eigene Komposition; Einzeltöne: University of Iowa Electronic Music Studios, Musical Instrument Samples, Versilian Community Sample Library, VSCO 2 Community Edition | Einzeltöne: CC0 1.0, frei verwendbar "for any projects, without restrictions" | Einzeltöne gestimmt, neu gespielt, gemischt, mit Synthese ergänzt |
| triton_base.webm | https://github.com/sgossner/VCSL, https://github.com/sgossner/VSCO-2-CE | eigene Komposition; Einzeltöne: Versilian Community Sample Library, VSCO 2 Community Edition | Einzeltöne: CC0 1.0 | Einzeltöne gestimmt, neu gespielt, gemischt, mit Synthese ergänzt |
| triton_finale_answer.webm | https://theremin.music.uiowa.edu/MIS.html, https://github.com/sgossner/VCSL, https://github.com/sgossner/VSCO-2-CE | eigene Komposition; Einzeltöne: University of Iowa Electronic Music Studios, Musical Instrument Samples, Versilian Community Sample Library, VSCO 2 Community Edition | Einzeltöne: CC0 1.0, frei verwendbar "for any projects, without restrictions" | Einzeltöne gestimmt, neu gespielt, gemischt, mit Synthese ergänzt |
| triton_finale_listen.webm | https://theremin.music.uiowa.edu/MIS.html, https://github.com/sgossner/VCSL, https://github.com/sgossner/VSCO-2-CE | eigene Komposition; Einzeltöne: University of Iowa Electronic Music Studios, Musical Instrument Samples, Versilian Community Sample Library, VSCO 2 Community Edition | Einzeltöne: CC0 1.0, frei verwendbar "for any projects, without restrictions" | Einzeltöne gestimmt, neu gespielt, gemischt, mit Synthese ergänzt |
| homecoming.webm | https://theremin.music.uiowa.edu/MIS.html, https://github.com/sgossner/VCSL, https://github.com/sgossner/VSCO-2-CE | eigene Komposition; Einzeltöne: University of Iowa Electronic Music Studios, Musical Instrument Samples, Versilian Community Sample Library, VSCO 2 Community Edition | Einzeltöne: CC0 1.0, frei verwendbar "for any projects, without restrictions" | Einzeltöne gestimmt, neu gespielt, gemischt, mit Synthese ergänzt |
| credits.webm | https://theremin.music.uiowa.edu/MIS.html, https://github.com/sgossner/VCSL, https://github.com/sgossner/VSCO-2-CE | eigene Komposition; Einzeltöne: University of Iowa Electronic Music Studios, Musical Instrument Samples, Versilian Community Sample Library, VSCO 2 Community Edition | Einzeltöne: CC0 1.0, frei verwendbar "for any projects, without restrictions" | Einzeltöne gestimmt, neu gespielt, gemischt, mit Synthese ergänzt |
| optional_worlds.webm | https://github.com/sgossner/VCSL, https://github.com/sgossner/VSCO-2-CE | eigene Komposition; Einzeltöne: Versilian Community Sample Library, VSCO 2 Community Edition | Einzeltöne: CC0 1.0 | Einzeltöne gestimmt, neu gespielt, gemischt, mit Synthese ergänzt |
| discovery.webm | https://github.com/sgossner/VCSL, https://github.com/sgossner/VSCO-2-CE | eigene Komposition; Einzeltöne: Versilian Community Sample Library, VSCO 2 Community Edition | Einzeltöne: CC0 1.0 | Einzeltöne gestimmt, neu gespielt, gemischt, mit Synthese ergänzt |
| objective.webm | https://github.com/sgossner/VCSL | eigene Komposition; Einzeltöne: Versilian Community Sample Library | Einzeltöne: CC0 1.0 | Einzeltöne gestimmt, neu gespielt, gemischt, mit Synthese ergänzt |
| life_found.webm | https://theremin.music.uiowa.edu/MIS.html, https://github.com/sgossner/VCSL, https://github.com/sgossner/VSCO-2-CE | eigene Komposition; Einzeltöne: University of Iowa Electronic Music Studios, Musical Instrument Samples, Versilian Community Sample Library, VSCO 2 Community Edition | Einzeltöne: CC0 1.0, frei verwendbar "for any projects, without restrictions" | Einzeltöne gestimmt, neu gespielt, gemischt, mit Synthese ergänzt |
| crash.webm | https://theremin.music.uiowa.edu/MIS.html, https://github.com/sgossner/VCSL, https://github.com/sgossner/VSCO-2-CE | eigene Komposition; Einzeltöne: University of Iowa Electronic Music Studios, Musical Instrument Samples, Versilian Community Sample Library, VSCO 2 Community Edition | Einzeltöne: CC0 1.0, frei verwendbar "for any projects, without restrictions" | Einzeltöne gestimmt, neu gespielt, gemischt, mit Synthese ergänzt |

### Geräusche (`public/assets/audio/sfx/`)

Dateien einer Zeile entstehen gemeinsam aus den genannten Aufnahmen; einzelne Varianten nutzen nur einen Teil davon.

| Datei | Quell-URL | Urheber | Lizenz | Änderungen |
|---|---|---|---|---|
| engine_main_loop.webm, engine_lift_loop.webm, engine_atmo_loop.webm | https://archive.org/download/GOLD_TAPE_08_09_10_11_Aircraft-Jets/G08-26-Jet%20Idles.wav<br>https://archive.org/download/GOLD_TAPE_08_09_10_11_Aircraft-Jets/G10-06-Constant%20Jet%20Noise%20-%20Interior.wav<br>https://archive.org/download/GOLD_TAPE_08_09_10_11_Aircraft-Jets/G10-08-Constant%20Jet%20Noise%20-%20Interior.wav<br>https://archive.org/download/GOLD_TAPE_43_Seismic_Effects/G43-15-Rocket%20Lift%20Off.wav | USC Cinematic Arts / Sunset Editorial, Archiv-Upload: Craig Smith | CC0 1.0 | geschnitten, entbrummt, gefiltert (Übertragung durch Rumpf, Anzug, Luft oder Wasser), tiefer gestimmt, mit Synthese geschichtet, zu Loops geschlossen |
| rcs_1.webm, rcs_2.webm, rcs_3.webm, rcs_4.webm | https://archive.org/download/SSE_Library_AIR/BURST/AIRBrst_Carbon%20dioxide%20fire%20extinguisher%3B%20long%20blast_CS_USC.wav<br>https://archive.org/download/SSE_Library_AIR/BURST/AIRBrst_Carbon%20dioxide%20fire%20extinguisher_CS_USC.wav<br>https://archive.org/download/SSE_Library_AIR/BURST/AIRBrst_Steam%20or%20fire%20extinguisher%20blasts_CS_USC.wav<br>https://archive.org/download/SSE_Library_MECHANICAL/CLICK/MECHClik_Metal%20clicks%3B%20several%20takes_CS_USC.wav | USC Cinematic Arts / Sunset Editorial, Archiv-Upload: Craig Smith | CC0 1.0 | geschnitten, entbrummt, gefiltert (Übertragung durch Rumpf, Anzug, Luft oder Wasser), tiefer gestimmt, mit Synthese geschichtet, zu Loops geschlossen |
| cruise_loop.webm, cabin_loop.webm, avionics_loop.webm | https://archive.org/download/SSE_Library_MACHINES/HVAC/MACHHvac_Loud%20exhaust%20fan%20in%20large%20interior%20space_CS_USC.wav<br>https://archive.org/download/SSE_Library_MACHINES/MEDICAL/MACHMed_Operating%20room%20ventilation%20machine%3B%20Good_CS_USC.wav<br>https://archive.org/download/SSE_Library_MOTORS/TURBINE/MOTRTurb_Engine%20room%3B%20high%20whine%20from%20turbines_CS_USC.wav | USC Cinematic Arts / Sunset Editorial, Archiv-Upload: Craig Smith | CC0 1.0 | geschnitten, entbrummt, gefiltert (Übertragung durch Rumpf, Anzug, Luft oder Wasser), tiefer gestimmt, mit Synthese geschichtet, zu Loops geschlossen |
| switch_1.webm, switch_2.webm, switch_3.webm, switch_4.webm, core_pull.webm | https://archive.org/download/Designers-Choice-Collection-Metal/METAL/FRICTION/METLFric-Samsung%20Galaxy%20Smartphone%2C%20CU_Valve%20Squeaks_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/Red_Library_Metal/R16-35-Metal%20Thump.wav<br>https://archive.org/download/SSE_Library_MECHANICAL/CLICK/MECHClik_Metal%20clicks%3B%20several%20takes_CS_USC.wav<br>https://archive.org/download/SSE_Library_MECHANICAL/LOCK/MECHLock_Lock%20opens%3B%20could%20be%20door%3B%20gun%20or%20other%20small_CS_USC.wav<br>https://archive.org/download/SSE_Library_MECHANICAL/SWITCH/MECHSwtch_Footsteps%3B%20turning%20off%20several%20light%20switches_CS_USC.wav | Nicholas A. Judy (Designer's Choice UCS Collection); USC Cinematic Arts / Sunset Editorial, Archiv-Upload: Craig Smith | CC0 1.0 | geschnitten, entbrummt, gefiltert (Übertragung durch Rumpf, Anzug, Luft oder Wasser), tiefer gestimmt, mit Synthese geschichtet, zu Loops geschlossen |
| gear_extend.webm, gear_retract.webm | https://archive.org/download/Designers-Choice-Collection-Machines/MACHINES/PUMP/MACHPump-Samsung%20Galaxy%20Smartphone%2C%20CU_Intex%20Quick%20Fill%2C%20Start%2C%20Run%2C%20Stop_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/Red_Library_Air_Industry/R28-37-Big%20Blasts%20of%20Air.wav<br>https://archive.org/download/Red_Library_Metal/R15-07-Metal%20Clangs%20and%20Hollow%20Hits.wav<br>https://archive.org/download/Red_Library_Metal/R16-30-Large%20Metal%20Squeak.wav<br>https://archive.org/download/Red_Library_Metal/R16-35-Metal%20Thump.wav | Nicholas A. Judy (Designer's Choice UCS Collection); USC Cinematic Arts / Sunset Editorial, Archiv-Upload: Craig Smith | CC0 1.0 | geschnitten, entbrummt, gefiltert (Übertragung durch Rumpf, Anzug, Luft oder Wasser), tiefer gestimmt, mit Synthese geschichtet, zu Loops geschlossen |
| touchdown.webm, creak_1.webm, creak_2.webm, creak_3.webm, creak_4.webm, dock_clunk.webm | https://archive.org/download/Designers-Choice-Collection-Metal/METAL/IMPACT/METLImpt-Samsung%20Galaxy%20Smartphone%2C%20CU_Giant%20Tub_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/GOLD_TAPE_27_Creaks/G27-11-Ship%20Creaks.wav<br>https://archive.org/download/GOLD_TAPE_43_Seismic_Effects/G43-03-Light%20Rockslide.wav<br>https://archive.org/download/Red_Library_Air_Industry/R28-37-Big%20Blasts%20of%20Air.wav<br>https://archive.org/download/Red_Library_Creaks/R26-05-Very%20Large%20Door%20Creaks.wav<br>https://archive.org/download/Red_Library_Creaks/R29-47-Giant%20Door%20Creaks%20and%20Rattles.wav<br>https://archive.org/download/Red_Library_Metal/R16-30-Large%20Metal%20Squeak.wav<br>https://archive.org/download/Red_Library_Metal/R16-35-Metal%20Thump.wav | Nicholas A. Judy (Designer's Choice UCS Collection); USC Cinematic Arts / Sunset Editorial, Archiv-Upload: Craig Smith | CC0 1.0 | geschnitten, entbrummt, gefiltert (Übertragung durch Rumpf, Anzug, Luft oder Wasser), tiefer gestimmt, mit Synthese geschichtet, zu Loops geschlossen |
| entry_loop.webm, wind_mars_loop.webm, wind_titan_loop.webm, wind_venus_loop.webm, wind_jupiter_loop.webm | https://archive.org/download/GOLD_TAPE_43_Seismic_Effects/G43-09-Low%20Muffled%20Rumble.wav<br>https://archive.org/download/GOLD_TAPE_43_Seismic_Effects/G43-11-Earth%20Quake.wav<br>https://archive.org/download/GOLD_TAPE_43_Seismic_Effects/G43-15-Rocket%20Lift%20Off.wav<br>https://archive.org/download/GOLD_TAPE_55_56_Weather-Wind/G55-10-Slow%20Howling%20Wind.wav<br>https://archive.org/download/GOLD_TAPE_55_56_Weather-Wind/G55-13-Steady%20Wind.wav<br>https://archive.org/download/GOLD_TAPE_55_56_Weather-Wind/G56-22-Sandstorm.wav<br>https://archive.org/download/GOLD_TAPE_55_56_Weather-Wind/G56-23-Strong%20Steady%20Wind.wav<br>https://archive.org/download/GOLD_TAPE_55_56_Weather-Wind/G56-25-Low%20Wind.wav<br>https://archive.org/download/GOLD_TAPE_55_56_Weather-Wind/G56-28-Continuous%20Wind.wav<br>https://archive.org/download/GOLD_TAPE_55_56_Weather-Wind/G56-29-Light%20Wind.wav<br>https://archive.org/download/Red_Library_Nature_Wind/R27-28-Big%20Cold%20Winter%20Wind.wav | USC Cinematic Arts / Sunset Editorial, Archiv-Upload: Craig Smith | CC0 1.0 | geschnitten, entbrummt, gefiltert (Übertragung durch Rumpf, Anzug, Luft oder Wasser), tiefer gestimmt, mit Synthese geschichtet, zu Loops geschlossen |
| airlock_out.webm, airlock_in.webm, hatch.webm | https://archive.org/download/Designers-Choice-Collection-Machines/MACHINES/PUMP/MACHPump-Samsung%20Galaxy%20Smartphone%2C%20CU_Maintenance%20Free%20Pump%2C%20Running%2C%20Looped_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/GOLD_TAPE_27_Creaks/G27-03-Metallic%20Crank.wav<br>https://archive.org/download/Red_Library_Air_Industry/R17-35-Steam%20or%20Compressed%20Air.wav<br>https://archive.org/download/Red_Library_Metal/R15-07-Metal%20Clangs%20and%20Hollow%20Hits.wav<br>https://archive.org/download/SSE_Library_MECHANICAL/LOCK/MECHLock_Lock%20opens%3B%20could%20be%20door%3B%20gun%20or%20other%20small_CS_USC.wav | Nicholas A. Judy (Designer's Choice UCS Collection); USC Cinematic Arts / Sunset Editorial, Archiv-Upload: Craig Smith | CC0 1.0 | geschnitten, entbrummt, gefiltert (Übertragung durch Rumpf, Anzug, Luft oder Wasser), tiefer gestimmt, mit Synthese geschichtet, zu Loops geschlossen |
| breath_calm_loop.webm, breath_exert_loop.webm, suit_fan_loop.webm, suit_cloth_1.webm, suit_cloth_2.webm, suit_cloth_3.webm, suit_cloth_4.webm | https://archive.org/download/Designers-Choice-Collection-Cloth/CLOTH/IMPACT/CLOTHImpt-Samsung%20Galaxy%20Smartphone%2C%20CU_Swish%2C%20Impact%2C%20Fight_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/Designers-Choice-Collection-Machines/MACHINES/FAN/MACHFan-Blue%20Snowball%20Microphone%2C%20MCU_Handheld%2C%20Turn%20On%2C%20Run%20at%203%20Speeds%2C%20Off_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/SSE_Library_MACHINES/MEDICAL/MACHMed_Oxygen%20gas%20fed%20into%20mask%20or%20aqualung_CS_USC.wav | Nicholas A. Judy (Designer's Choice UCS Collection); USC Cinematic Arts / Sunset Editorial, Archiv-Upload: Craig Smith | CC0 1.0 | geschnitten, entbrummt, gefiltert (Übertragung durch Rumpf, Anzug, Luft oder Wasser), tiefer gestimmt, mit Synthese geschichtet, zu Loops geschlossen |
| step_regolith_1.webm, step_regolith_2.webm, step_regolith_3.webm, step_regolith_4.webm, step_regolith_5.webm, step_ice_1.webm, step_ice_2.webm, step_ice_3.webm, step_ice_4.webm, step_ice_5.webm, step_rock_1.webm, step_rock_2.webm, step_rock_3.webm, step_rock_4.webm, step_rock_5.webm, step_sand_1.webm, step_sand_2.webm, step_sand_3.webm, step_sand_4.webm, step_sand_5.webm, step_mars_1.webm, step_mars_2.webm, step_mars_3.webm, step_mars_4.webm, step_mars_5.webm, step_titan_1.webm, step_titan_2.webm, step_titan_3.webm, step_titan_4.webm, step_titan_5.webm, jump.webm, land.webm | https://archive.org/download/Designers-Choice-Collection-Cloth/CLOTH/IMPACT/CLOTHImpt-Samsung%20Galaxy%20Smartphone%2C%20CU_Swish%2C%20Impact%2C%20Fight_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/Red_Library_Footsteps_1/R10-10-Sliding%20Steps%20on%20Gravel.wav<br>https://archive.org/download/Red_Library_Footsteps_2/R10-35-Footsteps%20in%20Deep%20Snow.wav<br>https://archive.org/download/Red_Library_Footsteps_2/R10-45-Footsteps%20in%20Snow%20or%20Outdoor%20Terrain.wav<br>https://archive.org/download/Red_Library_Footsteps_2/R10-50-Footsteps%20On%20Hard%20Stone.wav<br>https://archive.org/download/Red_Library_Footsteps_3/R11-01-Footsteps%20on%20Gravel.wav<br>https://archive.org/download/Red_Library_Footsteps_3/R11-03-Walking%20on%20Gravel.wav<br>https://archive.org/download/Red_Library_Footsteps_3/R11-22-Uneven%20Footsteps%20on%20Dirt.wav<br>https://archive.org/download/Red_Library_Footsteps_4/R19-18-Footsteps%20on%20Gravel%20Path.wav<br>https://archive.org/download/Red_Library_Footsteps_4/R19-19-Slow%20Footsteps%20Deep%20Dirt.wav | Nicholas A. Judy (Designer's Choice UCS Collection); USC Cinematic Arts / Sunset Editorial, Archiv-Upload: Craig Smith | CC0 1.0 | geschnitten, entbrummt, gefiltert (Übertragung durch Rumpf, Anzug, Luft oder Wasser), tiefer gestimmt, mit Synthese geschichtet, zu Loops geschlossen |
| ui_move.webm, ui_select.webm, ui_back.webm, ui_map.webm, ui_objective.webm, ui_warn.webm, ui_caution.webm, scan_loop.webm, scan_confirm.webm | https://archive.org/download/Designers-Choice-Collection-Computers/COMPUTERS/KEYBOARD%20%26%20MOUSE/CMPTKey-Blue%20Snowball%20Microphone_Logitech%20M185%20Mouse%2C%20Clicking_Nicholas%20Judy_DC01.wav | Nicholas A. Judy (Designer's Choice UCS Collection) | CC0 1.0 | geschnitten, entbrummt, gefiltert (Übertragung durch Rumpf, Anzug, Luft oder Wasser), tiefer gestimmt, mit Synthese geschichtet, zu Loops geschlossen |
| radio_static_loop.webm, radio_on.webm, radio_off.webm | https://archive.org/download/Red_Library_Communications/R18-23-Shortwave%20Radio%20Tunes%20Randomly.wav<br>https://archive.org/download/SSE_Library_COMMUNICATIONS/STATIC/COMStatic_Shortwave%20radio%20with%20electrical%20noises%20%26_CS_USC.wav<br>https://archive.org/download/SSE_Library_MECHANICAL/CLICK/MECHClik_Metal%20clicks%3B%20several%20takes_CS_USC.wav | USC Cinematic Arts / Sunset Editorial, Archiv-Upload: Craig Smith | CC0 1.0 | geschnitten, entbrummt, gefiltert (Übertragung durch Rumpf, Anzug, Luft oder Wasser), tiefer gestimmt, mit Synthese geschichtet, zu Loops geschlossen |
| dust_hit_1.webm, dust_hit_2.webm, dust_hit_3.webm, dust_hit_4.webm, dust_hit_5.webm | keine: vollständig synthetisiert | eigene Synthese | eigenes Werk | - |
| underwater_loop.webm, capsule_motor_loop.webm, melt_loop.webm, bubbles_1.webm, bubbles_2.webm, bubbles_3.webm, geyser_loop.webm | https://archive.org/download/Designers-Choice-Collection-Machines/MACHINES/PUMP/MACHPump-Samsung%20Galaxy%20Smartphone%2C%20CU_Maintenance%20Free%20Pump%2C%20Running%2C%20Looped_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/Designers-Choice-Collection-Water/WATER/BUBBLES/WATRBubl-Samsung%20Galaxy%20Smartphone%2C%20CU_Large%20Cauldron%20Bubbling_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/Designers-Choice-Collection-Water/WATER/BUBBLES/WATRBubl-Samsung%20Galaxy%20Smartphone_Bubble%2C%20Glugs%2C%20Multiple%2C%20Short%2001_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/Designers-Choice-Collection-Water/WATER/BUBBLES/WATRBubl-Samsung%20Galaxy%20Smartphone_Bubble%2C%20Glugs%2C%20Multiple%2C%20Short%2002_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/Designers-Choice-Collection-Water/WATER/MOVEMENT/WATRMvmt-Blue%20Snowball%20Microphone%2C%20MCU_Water%20Swirling%2C%20Closed%20Lid_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/GOLD_TAPE_27_Creaks/G27-11-Ship%20Creaks.wav<br>https://archive.org/download/GOLD_TAPE_43_Seismic_Effects/G43-09-Low%20Muffled%20Rumble.wav<br>https://archive.org/download/Red_Library_Water_2/R25-04-Blow%20Bubbles%20with%20Straw.wav<br>https://archive.org/download/SSE_Library_WATER/STEAM/WATRStm_Steam%20or%20air%20hissing_CS_USC.wav | Nicholas A. Judy (Designer's Choice UCS Collection); USC Cinematic Arts / Sunset Editorial, Archiv-Upload: Craig Smith | CC0 1.0 | geschnitten, entbrummt, gefiltert (Übertragung durch Rumpf, Anzug, Luft oder Wasser), tiefer gestimmt, mit Synthese geschichtet, zu Loops geschlossen |
| ice_crack_1.webm, ice_crack_2.webm, ice_crack_3.webm, ice_crack_4.webm, ice_crack_5.webm, ice_crack_6.webm | https://archive.org/download/Designers-Choice-Collection-Ice/ICE/BREAK/ICEBrk-Samsung%20Galaxy%20Smartphone%2C%20CU_Breaking%2C%20X2_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/Designers-Choice-Collection-Ice/ICE/FRICTION/ICEFric-Samsung%20Galaxy%20Smartphone%2C%20CU_Crackle%2C%20Creak_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/GOLD_TAPE_27_Creaks/G27-11-Ship%20Creaks.wav<br>https://archive.org/download/Red_Library_Creaks/R26-05-Very%20Large%20Door%20Creaks.wav<br>https://archive.org/download/Red_Library_Creaks/R28-03-Large%20Wood%20Ship%20Creaking.wav<br>https://archive.org/download/SSE_Library_ICE/CRASH%20%26%20DEBRIS/ICECrsh_Dropping%20large%20piece%20of%20ice%20onto%20cement%3B_CS_USC.wav | Nicholas A. Judy (Designer's Choice UCS Collection); USC Cinematic Arts / Sunset Editorial, Archiv-Upload: Craig Smith | CC0 1.0 | geschnitten, entbrummt, gefiltert (Übertragung durch Rumpf, Anzug, Luft oder Wasser), tiefer gestimmt, mit Synthese geschichtet, zu Loops geschlossen |
| nereus_ping.webm, singer_call_1.webm, singer_call_2.webm, singer_call_3.webm, singer_call_4.webm, singer_call_5.webm, grazer_scrape_1.webm, grazer_scrape_2.webm, grazer_scrape_3.webm, grazer_scrape_4.webm, floater_breath_1.webm, floater_breath_2.webm, floater_breath_3.webm, film_resonance_loop.webm, fan_shimmer_loop.webm, choir_1.webm, choir_2.webm, choir_3.webm, choir_4.webm, choir_5.webm | https://archive.org/download/Designers-Choice-Collection-Ice/ICE/FRICTION/ICEFric-Samsung%20Galaxy%20Smartphone%2C%20CU_Crackle%2C%20Creak_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/Red_Library_Air_Industry/R28-07-Big%20Blasts%20of%20Air.wav<br>https://archive.org/download/Red_Library_Metal/R16-42-Metal%20Scraping%20and%20Screeching.wav | Nicholas A. Judy (Designer's Choice UCS Collection); USC Cinematic Arts / Sunset Editorial, Archiv-Upload: Craig Smith | CC0 1.0 | geschnitten, entbrummt, gefiltert (Übertragung durch Rumpf, Anzug, Luft oder Wasser), tiefer gestimmt, mit Synthese geschichtet, zu Loops geschlossen |
| pulse_lub.webm, pulse_dub.webm, pulse_third.webm, pulse_deep.webm, signal_1_loop.webm, signal_2_loop.webm, signal_3_loop.webm, signal_4_loop.webm, signal_5_loop.webm | keine: vollständig synthetisiert | eigene Synthese | eigenes Werk | - |

Zusätzlich verwenden Kreaturen und Aufsetzgeräusche einzelne Schlagwerktöne aus VSCO 2 CE, VCSL und der Iowa-Sammlung (Bassdrum, Becken, Tamtam).

### Ergänzungen (`tools/audio/extra.py`)

| Datei | Quell-URL | Urheber | Lizenz | Änderungen |
|---|---|---|---|---|
| layer_danger.webm, layer_awe.webm, layer_life.webm | https://theremin.music.uiowa.edu/MIS.html, https://github.com/sgossner/VCSL, https://github.com/sgossner/VSCO-2-CE | eigene Komposition und Synthese; gestrichene Becken/Tamtam, Bassdrum aus diesen Sammlungen | CC0 1.0; Iowa: frei verwendbar | gedehnt, gestimmt, gemischt |
| impact_hull.webm, pulse_breath.webm, pulse_choir.webm, pulse_fourth.webm, pulse_sing.webm, pump_loop.webm, rx_loop.webm, sonar_ping.webm, spool_down.webm, spool_up.webm, womb_loop.webm | https://archive.org/download/Designers-Choice-Collection-Machines/MACHINES/PUMP/MACHPump-Samsung%20Galaxy%20Smartphone%2C%20CU_Maintenance%20Free%20Pump%2C%20Running%2C%20Looped_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/Designers-Choice-Collection-Metal/METAL/IMPACT/METLImpt-Samsung%20Galaxy%20Smartphone%2C%20CU_Giant%20Tub_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/Red_Library_Air_Industry/R28-07-Big%20Blasts%20of%20Air.wav<br>https://archive.org/download/Red_Library_Metal/R16-30-Large%20Metal%20Squeak.wav<br>https://archive.org/download/Red_Library_Metal/R16-35-Metal%20Thump.wav<br>https://archive.org/download/SSE_Library_DIRT_SAND/MOVEMENT/DIRTMvmt_Falling%20rock%20%26%20dirt%20debris_CS_USC.wav<br>https://archive.org/download/SSE_Library_MACHINES/MEDICAL/MACHMed_Operating%20room%20ventilation%20machine%3B%20Good_CS_USC.wav<br>https://archive.org/download/SSE_Library_MECHANICAL/CLICK/MECHClik_Metal%20clicks%3B%20several%20takes_CS_USC.wav | USC Cinematic Arts / Sunset Editorial (Archiv-Upload: Craig Smith); Nicholas A. Judy; eigene Synthese | CC0 1.0 | geschnitten, gefiltert, verlangsamt, mit Synthese geschichtet; pulse_*, womb_loop, rx_loop, sonar_ping überwiegend oder ganz synthetisch |

### Kampf, Bauen, Spannung (`tools/audio/action.py`)

| Datei | Quell-URL | Urheber | Lizenz | Änderungen |
|---|---|---|---|---|
| schuerfer_drive_loop.webm, schuerfer_anchor.webm, schuerfer_blow_1.webm, schuerfer_blow_2.webm, schuerfer_blow_3.webm, schuerfer_ring.webm, schuerfer_open.webm, schuerfer_close.webm, schuerfer_hit.webm, schuerfer_off.webm | https://archive.org/download/Designers-Choice-Collection-Machines/MACHINES/CONSTRUCTION/MACHCnst-CU_Pile%20Driver%20Pounds%2C%20Looped_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/Designers-Choice-Collection-Machines/MACHINES/PUMP/MACHPump-Samsung%20Galaxy%20Smartphone%2C%20CU_Intex%20Quick%20Fill%2C%20Start%2C%20Run%2C%20Stop_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/Designers-Choice-Collection-Metal/METAL/IMPACT/METLImpt-Samsung%20Galaxy%20Smartphone%2C%20CU_Giant%20Tub_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/Designers-Choice-Collection-Rocks/ROCKS/CRASH%20%26%20DEBRIS/ROCKCrsh-Samsung%20Galaxy%20Smartphone%2C%20CU_Small%20Stones%2C%20Kicked%2C%20X4_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/GOLD_TAPE_43_Seismic_Effects/G43-05-Small%20Rockslide.wav<br>https://archive.org/download/Red_Library_Air_Industry/R17-35-Steam%20or%20Compressed%20Air.wav<br>https://archive.org/download/Red_Library_Creaks/R26-05-Very%20Large%20Door%20Creaks.wav<br>https://archive.org/download/Red_Library_Metal/R15-07-Metal%20Clangs%20and%20Hollow%20Hits.wav<br>https://archive.org/download/Red_Library_Metal/R16-30-Large%20Metal%20Squeak.wav<br>https://archive.org/download/Red_Library_Metal/R16-35-Metal%20Thump.wav<br>https://archive.org/download/SSE_Library_DIRT_SAND/MOVEMENT/DIRTMvmt_Falling%20rock%20%26%20dirt%20debris_CS_USC.wav<br>https://archive.org/download/SSE_Library_ICE/CRASH%20%26%20DEBRIS/ICECrsh_Cement%20slab%20falling%20onto%20ice%3B%20ice%20crash%3B_CS_USC.wav<br>https://archive.org/download/SSE_Library_MECHANICAL/CLICK/MECHClik_Metal%20clicks%3B%20several%20takes_CS_USC.wav<br>https://archive.org/download/SSE_Library_MECHANICAL/LOCK/MECHLock_Lock%20opens%3B%20could%20be%20door%3B%20gun%20or%20other%20small_CS_USC.wav | USC Cinematic Arts / Sunset Editorial (Archiv-Upload: Craig Smith); Nicholas A. Judy; eigene Synthese | CC0 1.0 | geschnitten, entbrummt, gefiltert, verlangsamt, mit Synthese geschichtet, zu Loops geschlossen |
| beam_hit_loop.webm, beam_confirm.webm, beam_jam.webm | https://archive.org/download/SSE_Library_MECHANICAL/CLICK/MECHClik_Metal%20clicks%3B%20several%20takes_CS_USC.wav | USC Cinematic Arts / Sunset Editorial (Archiv-Upload: Craig Smith); Nicholas A. Judy; eigene Synthese | CC0 1.0 | geschnitten, entbrummt, gefiltert, verlangsamt, mit Synthese geschichtet, zu Loops geschlossen |
| knock_suit.webm | https://archive.org/download/Designers-Choice-Collection-Cloth/CLOTH/IMPACT/CLOTHImpt-Blue%20Snowball%20Microphone%2C%20CU_Glove%20Slap_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/Designers-Choice-Collection-Cloth/CLOTH/IMPACT/CLOTHImpt-Samsung%20Galaxy%20Smartphone%2C%20CU_Swish%2C%20Impact%2C%20Fight_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/SSE_Library_MACHINES/MEDICAL/MACHMed_Oxygen%20gas%20fed%20into%20mask%20or%20aqualung_CS_USC.wav | USC Cinematic Arts / Sunset Editorial (Archiv-Upload: Craig Smith); Nicholas A. Judy; eigene Synthese | CC0 1.0 | geschnitten, entbrummt, gefiltert, verlangsamt, mit Synthese geschichtet, zu Loops geschlossen |
| post_set.webm, post_take.webm, anchor_set.webm | https://archive.org/download/Designers-Choice-Collection-Metal/METAL/IMPACT/METLImpt-Samsung%20Galaxy%20Smartphone%2C%20MCU_Stake%2C%20Hammer%2C%20Hit%2C%20Tent%2C%20Vampire_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/Designers-Choice-Collection-Rocks/ROCKS/CRASH%20%26%20DEBRIS/ROCKCrsh-Samsung%20Galaxy%20Smartphone%2C%20CU_Small%20Stones%2C%20Kicked%2C%20X4_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/GOLD_TAPE_27_Creaks/G27-01-Ratchet%20Crank.wav<br>https://archive.org/download/Red_Library_Metal/R15-07-Metal%20Clangs%20and%20Hollow%20Hits.wav<br>https://archive.org/download/Red_Library_Metal/R16-35-Metal%20Thump.wav<br>https://archive.org/download/SSE_Library_MECHANICAL/CLICK/MECHClik_Metal%20clicks%3B%20several%20takes_CS_USC.wav<br>https://archive.org/download/SSE_Library_MECHANICAL/LOCK/MECHLock_Lock%20opens%3B%20could%20be%20door%3B%20gun%20or%20other%20small_CS_USC.wav<br>https://archive.org/download/SSE_Library_MECHANICAL/SWITCH/MECHSwtch_Footsteps%3B%20turning%20off%20several%20light%20switches_CS_USC.wav | USC Cinematic Arts / Sunset Editorial (Archiv-Upload: Craig Smith); Nicholas A. Judy; eigene Synthese | CC0 1.0 | geschnitten, entbrummt, gefiltert, verlangsamt, mit Synthese geschichtet, zu Loops geschlossen |
| bolt_near.webm | https://archive.org/download/Designers-Choice-Collection-Metal/METAL/IMPACT/METLImpt-Samsung%20Galaxy%20Smartphone%2C%20CU_Giant%20Tub_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/GOLD_TAPE_43_Seismic_Effects/G43-09-Low%20Muffled%20Rumble.wav<br>https://archive.org/download/SSE_Library_MECHANICAL/CLICK/MECHClik_Metal%20clicks%3B%20several%20takes_CS_USC.wav<br>https://archive.org/download/SSE_Library_WEATHER/THUNDER/THUN_Thunderclap%3B%20strong%20but%20dull%3B%20could%20be%20explo_CS_USC.wav<br>https://archive.org/download/SSE_Library_WEATHER/THUNDER/THUN_Thunderclap%3B%20strong%3B%20distant%3B%20could%20be%20explo_CS_USC.wav | USC Cinematic Arts / Sunset Editorial (Archiv-Upload: Craig Smith); Nicholas A. Judy; eigene Synthese | CC0 1.0 | geschnitten, entbrummt, gefiltert, verlangsamt, mit Synthese geschichtet, zu Loops geschlossen |
| gust_loop.webm, mast_creak_1.webm, mast_creak_2.webm, mast_creak_3.webm, mast_fall.webm, mast_hit.webm | https://archive.org/download/Designers-Choice-Collection-Metal/METAL/IMPACT/METLImpt-Samsung%20Galaxy%20Smartphone%2C%20CU_Giant%20Tub_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/Designers-Choice-Collection-Rocks/ROCKS/CRASH%20%26%20DEBRIS/ROCKCrsh-Samsung%20Galaxy%20Smartphone%2C%20CU_Small%20Stones%2C%20Kicked%2C%20X4_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/GOLD_TAPE_55_56_Weather-Wind/G55-10-Slow%20Howling%20Wind.wav<br>https://archive.org/download/GOLD_TAPE_55_56_Weather-Wind/G56-18-Hurricane%20Wind.wav<br>https://archive.org/download/Red_Library_Creaks/R26-05-Very%20Large%20Door%20Creaks.wav<br>https://archive.org/download/Red_Library_Metal/R15-07-Metal%20Clangs%20and%20Hollow%20Hits.wav<br>https://archive.org/download/Red_Library_Metal/R16-30-Large%20Metal%20Squeak.wav<br>https://archive.org/download/Red_Library_Metal/R16-34-Banging%20Metal%20Pipe.wav<br>https://archive.org/download/Red_Library_Metal/R16-42-Metal%20Scraping%20and%20Screeching.wav<br>https://archive.org/download/SSE_Library_MECHANICAL/CLICK/MECHClik_Metal%20clicks%3B%20several%20takes_CS_USC.wav | USC Cinematic Arts / Sunset Editorial (Archiv-Upload: Craig Smith); Nicholas A. Judy; eigene Synthese | CC0 1.0 | geschnitten, entbrummt, gefiltert, verlangsamt, mit Synthese geschichtet, zu Loops geschlossen |
| carrier_loop.webm, geiger_1.webm, geiger_2.webm, geiger_3.webm, geiger_4.webm | keine: vollständig synthetisiert | eigene Synthese | eigenes Werk | - |
| ice_shatter_1.webm, ice_shatter_2.webm, ice_shatter_3.webm, ice_hull_1.webm, ice_hull_2.webm | https://archive.org/download/Designers-Choice-Collection-Ice/ICE/BREAK/ICEBrk-Samsung%20Galaxy%20Smartphone%2C%20CU_Breaking%2C%20X2_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/Designers-Choice-Collection-Ice/ICE/FRICTION/ICEFric-Samsung%20Galaxy%20Smartphone%2C%20CU_Crackle%2C%20Creak_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/Designers-Choice-Collection-Metal/METAL/IMPACT/METLImpt-Samsung%20Galaxy%20Smartphone%2C%20CU_Giant%20Tub_Nicholas%20Judy_TDC.wav<br>https://archive.org/download/Red_Library_Metal/R16-30-Large%20Metal%20Squeak.wav<br>https://archive.org/download/Red_Library_Metal/R16-35-Metal%20Thump.wav<br>https://archive.org/download/SSE_Library_ICE/CRASH%20%26%20DEBRIS/ICECrsh_Cement%20slab%20falling%20onto%20ice%3B%20ice%20crash%3B_CS_USC.wav<br>https://archive.org/download/SSE_Library_ICE/CRASH%20%26%20DEBRIS/ICECrsh_Dropping%20large%20piece%20of%20ice%20onto%20cement%3B_CS_USC.wav | USC Cinematic Arts / Sunset Editorial (Archiv-Upload: Craig Smith); Nicholas A. Judy; eigene Synthese | CC0 1.0 | geschnitten, entbrummt, gefiltert, verlangsamt, mit Synthese geschichtet, zu Loops geschlossen |

---

## Credits – Stimmen (public/assets/voice)

Alle Stimmen sind **vollständig synthetisch**. Es wurde keine reale Person geklont: Die drei Referenzstimmen
(`tools/voice/refs/*.flac`) wurden vom Modell allein aus einer Textbeschreibung erfunden („Voice Design“).
Ines Falk, LOT und Johanna Arndt sind Figuren des Spiels. Die Sprachausgabe ist KI-generiert.

| Datei | Quelle | Urheber | Lizenz | Änderungen |
|---|---|---|---|---|
| `public/assets/voice/*.webm` (200 Clips) | Eigene Synthese mit [openbmb/VoxCPM2](https://huggingface.co/openbmb/VoxCPM2) (Snapshot 7936080b), Text: `src/story/lines.json` | ECHOLOT-Projekt; Modell: OpenBMB / VoxCPM Team | Modellgewichte und Code Apache-2.0 (Modellkarte: „free for commercial use“); Ausgabe gehört zum Projekt | Auswahl aus mehreren Takes je Zeile (meist 3–4, schwierige Zeilen bis 14; `m8_04` aus vier Abschnitten montiert), Schnitt, EQ, De-Esser, Kompression, Funk-/Kabinen-/Archivklang, −18 LUFS, Opus 56 kbit/s |
| `public/assets/voice-en/*.webm` (196 Clips) | wie oben, englischer Text (Feld `en` in `src/story/lines.json`) | ECHOLOT-Projekt; Modell: OpenBMB / VoxCPM Team | wie oben | englische Fassung, auf dieselbe Weise hergestellt |
| `tools/voice/refs/{lot,falk,johanna}.flac` | wie oben (Voice Design aus Text, `tools/voice/audition.py`) | ECHOLOT-Projekt | wie oben | keine |
| `tools/voice/refs/{lot,falk,johanna}_en.flac` | wie oben (englische Takes, erzeugt mit den deutschen Referenzstimmen) | ECHOLOT-Projekt | wie oben | keine |

Nur als Werkzeug zur Prüfung benutzt, nicht ausgeliefert:

| Werkzeug | Quelle | Lizenz | Zweck |
|---|---|---|---|
| Whisper large-v3-turbo (über faster-whisper) | https://github.com/SYSTRAN/faster-whisper, https://huggingface.co/openai/whisper-large-v3-turbo | MIT | Rücktranskription, WER |
| wav2vec2-lv-60-espeak-cv-ft | https://huggingface.co/facebook/wav2vec2-lv-60-espeak-cv-ft | Apache-2.0 | Lautschrift-Kontrolle der Aussprache |
| espeak-ng (über phonemizer/espeakng-loader) | https://github.com/espeak-ng/espeak-ng | GPL-3.0 (nur lokal ausgeführt) | Soll-Lautschrift |
| UTMOS22 strong (ONNX) | https://huggingface.co/OpenVoiceOS-Model-Exports/utmos-onnx | MIT | Natürlichkeit (MOS-Schätzung) |
| spkrec-ecapa-voxceleb | https://huggingface.co/speechbrain/spkrec-ecapa-voxceleb | Apache-2.0 | Sprecher-Konsistenz |
| Praat (parselmouth), librosa, SciPy, pyloudnorm, FFmpeg/libopus | – | GPL-3.0 / ISC / BSD / MIT / LGPL+BSD (nur Werkzeuge) | Tonhöhe, Mastering, Kodierung |

---

## Oberfläche

### Bilder der Systemkarte und des Logbuchs (src/ui/thumbs)
Zugeschnitten, freigestellt und verkleinert; bei einigen Farbsättigung oder Farbton angepasst (Neptun auf den echten, blasseren Ton).

- Mond: „Moon nearside LRO“, NASA/GSFC/Arizona State University, gemeinfrei
- Merkur: „Mercury in true color“, NASA/JHUAPL/Carnegie Institution, gemeinfrei
- Venus: Mariner 10, NASA/JPL-Caltech, gemeinfrei
- Erde: DSCOVR/EPIC, NASA/NOAA, gemeinfrei
- Mars, Phobos, Deimos: Viking und Mars Reconnaissance Orbiter, NASA/JPL-Caltech/USGS/University of Arizona, gemeinfrei
- Ceres: Dawn, NASA/JPL-Caltech/UCLA/MPS/DLR/IDA, gemeinfrei
- Jupiter, Io, Europa, Ganymed, Kallisto: Hubble, Galileo und Voyager, NASA/ESA/JPL-Caltech/DLR, gemeinfrei
- Saturn, Mimas, Enceladus, Tethys, Dione, Rhea, Titan, Iapetus: Cassini, NASA/JPL-Caltech/Space Science Institute, gemeinfrei
- Uranus, Miranda, Ariel, Umbriel, Titania, Oberon, Neptun, Triton: Voyager 2, NASA/JPL-Caltech/USGS, gemeinfrei
- Pluto, Charon: New Horizons, NASA/JHUAPL/SwRI, gemeinfrei
- Bezogen über Wikimedia Commons und das NASA Photojournal

### Schriften
- Barlow und Barlow Condensed, Jeremy Tribby, SIL Open Font License 1.1 (Pakete @fontsource)
- B612 Mono, Airbus, ENAC und Intactile Design, SIL Open Font License 1.1 (Paket @fontsource)
