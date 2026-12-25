#!/bin/bash
# Downloads every input of the pipeline into $GEO_WORK (about 15 GB with the CTX tile). "fetch.sh check" only tests the URLs.
# Large controlled mosaics (LOLA/Kaguya 512 ppd, Mercury BDR 166 m, Europa E6ESBRTPLN01) are cloud-optimised files; the scripts read just the windows they need.
W=${GEO_WORK:-/tmp/echolot_geo_rocky}; M=https://asc-pds-services.s3.us-west-2.amazonaws.com/mosaic; A=https://asc-astropedia.s3.us-west-2.amazonaws.com; N=https://asc-planetarynames-data.s3.us-west-2.amazonaws.com; P=https://pds-geosciences.wustl.edu
get() { if [ "$MODE" = check ]; then echo "$(curl -sS -m 60 -o /dev/null -r 0-99 -w '%{http_code}' "$1") $1"; else mkdir -p "$(dirname "$W/$2")"; [ -s "$W/$2" ] || curl -fsS --retry 3 -o "$W/$2" "$1"; fi; }
MODE=$1
for f in Callisto_Voyager_GalileoSSI_global_mosaic_1km Ceres_Dawn_FC_DLR_global_20ppd_Oct2015 Ceres_Dawn_FC_HAMO_DTM_DLR_Global_60ppd_Oct2016 Charon_NewHorizons_Global_DEM_300m_Jul2017_16bit Charon_NewHorizons_Global_Mosaic_300m_Jul2017_8bit \
  Pluto_NewHorizons_Global_DEM_300m_Jul2017_16bit Pluto_NewHorizons_Global_Mosaic_300m_Jul2017_8bit Dione_Cassini_Voyager_mosaic_global_154m Rhea_Cassini_Voyager_mosaic_global_417m Tethys_Cassini_mosaic_global_293m Iapetus_Cassini_Voyager_mosaic_global_783m \
  Europa_Voyager_GalileoSSI_global_mosaic_500m Ganymede_Voyager_GalileoSSI_global_mosaic_1km Ganymede_Voyager_GalileoSSI_Global_ClrMosaic_1435m Io_Galileo_SSI_Global_Mosaic_1km Io_GalileoSSI-Voyager_Global_Mosaic_ClrMerge_1km Mars_MGS_TES_Albedo_mosaic_global_7410m Mars_Viking_ClrMosaic_global_925m \
  Mercury_MESSENGER_MDIS_Basemap_MD3Color_Mosaic_Global_665m Mercury_Messenger_USGS_DEM_Global_665m_v2 Phobos_ME_HRSC_DEM_Global_2ppd Phobos_Viking_Mosaic_40ppd_DLRcontrol Titan_ISS_P19658_Mosaic_Global_4km Titan_SAR_HiSAR_MosaicThru_T104p_Jan2015_clon0_128ppd Triton_Voyager2_ClrMosaic_GlobalFill_600m; do get $M/$f.tif src/$f.tif; done
for f in Enceladus_Cassini_DEM_global_200m_schenk2024 Enceladus_Cassini_mosaic_global_100m_schenk2024; do get $A/Enceladus/Cassini/$f.tif src/$f.tif; done
get $A/Titan/Cassini/GTDR/gtdr-data.zip src/gtdr/gtdr.zip
for f in miranda ariel umbriel_titania_oberon; do get $N/${f}_I-1920_300dpi.pdf pdf/${f}_I-1920_300dpi.pdf; done
S=https://assets.science.nasa.gov/content/dam/science/cds/svs/a000000/a004700/a004720; for f in lroc_color_poles_8k lroc_color_16bit_srgb_8k; do get $S/$f.tif src/$f.tif; done
get $P/lro/lro-l-lola-3-rdr-v1/lrolol_1xxx/data/lola_gdr/cylindrical/img/ldem_16.img src/ldem_16.img
get $P/mgs/mgs-m-mola-5-megdr-l3-v1/mgsl_300x/meg016/megt90n000eb.img src/megt90n000eb.img
if [ "$MODE" = check ]; then get $P/mgs/mgs-m-mola-5-megdr-l3-v1/mgsl_300x/meg128/megt00n270hb.img; else mkdir -p "$W/src/mola128"; curl -fsS -r 0-32440319 -o "$W/src/mola128/win.img" $P/mgs/mgs-m-mola-5-megdr-l3-v1/mgsl_300x/meg128/megt00n270hb.img; fi
get https://murray-lab.caltech.edu/CTX/V01/tiles/MurrayLab_GlobalCTXMosaic_V01_E-072_N-08.zip src/ctx72.zip
get $M/Europa/Europa_mosaics/Europa_Mosaics_Equirectangular.zip src/europa.zip
for p in PIA01490 PIA17214 PIA18434 PIA18435 PIA18436 PIA18437 PIA18438 PIA18439; do get https://images-assets.nasa.gov/image/$p/$p~orig.jpg img/$p.jpg; done
[ "$MODE" = check ] && exit
mkdir -p "$W/ctx" "$W/eur" "$W/nom" "$W/log"; unzip -jno "$W/src/ctx72.zip" '*_Mosaic.tif' -d "$W/ctx"; unzip -jno "$W/src/europa.zip" '*E6ESBRTPLN01*' -d "$W/eur"
for f in "$W"/pdf/*.pdf; do pdfimages -j "$f" "$W/nom/$(basename "$f" .pdf)"; done          # scans of the USGS I-1920 sheets
[ -s "$W/circles.json" ] || cp "$(dirname "$0")/circles.json" "$W/circles.json"             # first fit of the polar circles, then: python refine_circles.py
# order of the build: b_inner.py moon mercury mars; b_icy.py callisto ganymede io europa; b_outer.py enceladus titan triton; b_uranus.py miranda ariel umbriel titania oberon;
#   b_minor.py mimas tethys dione rhea iapetus pluto charon ceres phobos deimos; sites.py daedalus raditladi conamara candor damascus ligeia southcap verona; quantize.py; encode.py <ids>; assemble.py; sites.py check
