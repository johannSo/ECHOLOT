// Shared by the shaders of the cabin (src/entities/cockpitScreens.ts, CockpitRig). Written by Entities/Ship/CockpitRig.cs.
// Things that glow by themselves do not follow the sun but the measured exposure of the last picture: they always look equally
// bright. The C# side has already multiplied that in (cpA in the browser version).

// The cabin only casts shadows into the finest cascade: half its edge in m, up to
const float CABIN_CASCADE = 5.;

bool cabinCasts(mat4 projection) { return 1. / abs(projection[0][0]) <= CABIN_CASCADE; }
