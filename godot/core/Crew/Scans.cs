namespace Echolot.Core.Crew;

/// <summary>Port of src/story/crew/scans.ts: everything that can be measured. Bit in the card = place in this list: extend only at the end.</summary>
public static class Scans
{
    public static readonly IReadOnlyList<string> All =
    [
        "body_sun", "body_mercury", "body_venus", "body_earth", "body_moon", "body_mars", "body_phobos", "body_jupiter", "body_io", "body_europa",
        "body_ganymede", "body_callisto", "body_saturn", "body_mimas", "body_enceladus", "body_titan", "body_iapetus", "body_uranus", "body_miranda",
        "body_neptune", "body_triton", "body_pluto", "body_ceres",
        "ort_apollo11", "ort_tycho", "ort_daedalus", "ort_caloris", "ort_olympus", "ort_valles", "ort_jezero", "ort_loki", "ort_pele", "ort_osiris",
        "ort_valhalla", "ort_pwyll", "ort_huygens", "ort_verona", "ort_ringe",
        "schwebfaden", "rostschleier", "schweber", "eisweider", "saenger", "nereus", "faecher", "filmtreiber", "lichtchor",
        "find_erde", "find_sonne", "find_luecke", "find_jupiter", "find_saturn", "find_uranus", "find_neptun",
    ];
}
