using System.Numerics;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Game;

/// <summary>
/// Port of render() in src/render/clouds.ts: every number the three shaders of the clouds get, how the resolution is divided,
/// how the pictures are shaken and added up over time. Written as the rows of one uniform buffer (clouds.glslinc).
/// </summary>
public sealed class CloudNumbers(GameCore g, Clouds clouds)
{
    /// <summary>The rows of the buffer; names of the uniforms of the browser version.</summary>
    public enum Row
    {
        H, H2, D, K3,
        /// <summary>uC1, uH0 | uC2, uRl</summary>
        C1, C2,
        /// <summary>uUv0, uSh</summary>
        Uv,
        J, LodK,
        /// <summary>uUp, uFar | uE1, uFade | uN1, uFrame</summary>
        Up, East, North,
        /// <summary>uSunC, uCir | uSky, uCirH</summary>
        Sun, Sky,
        /// <summary>uHi, uAnv | uLo, uGS | uDeep, uMapL | uAir, uPix</summary>
        Hi, Lo, Deep, Air,
        /// <summary>uRay, uShear | uMie, uJets | uMieA, uT</summary>
        Rayleigh, Mie, MieAbs,
        Haze,
        /// <summary>uTN, STEPS | uTA, LSTEPS</summary>
        TileN, TileA,
        Amp, GasLo, GasHi, GasGain,
        /// <summary>uEN</summary>
        Streak,
        /// <summary>uJit, uRes</summary>
        Jitter,
        Flash0, Flash1, Clearing,
        /// <summary>uPrev as three rows that give x, y and w of the last picture; w of the first one = uBlend.</summary>
        PrevX, PrevY, PrevW,
        /// <summary>uDelta</summary>
        Delta,
        /// <summary>uSig, uObj, uSig for what is drawn over the clouds, uFarZ</summary>
        Haze2,
        Count,
    }

    private const int NoiseSize = 128, TileSize = 1024;
    private int _frame;
    private DVec3 _prevCamera, _prevX, _prevY, _prevW;

    public Vector4[] Rows { get; } = new Vector4[(int)Row.Count];
    /// <summary>uBlend: share of the new picture.</summary>
    public double Blend { get; private set; } = 1;
    /// <summary>Number of pictures added up.</summary>
    public int Warmth { get; private set; }

    /// <summary>uSig: haze in 1/m in front of things; and the same for what is drawn over the clouds.</summary>
    public double Haze { get; private set; }
    public double OverlayHaze { get; private set; }

    /// <summary>The picture of the march has a third to a fifth of the size of the scene, that of the sum half as much.</summary>
    public static int Divisor(string quality) => quality switch { "hoch" => 3, "mittel" => 4, _ => 5 };

    public static (int W, int H) Size(int width, int height, double divisor) =>
        (Math.Max(8, (int)MathX.Round(width / divisor)), Math.Max(8, (int)MathX.Round(height / divisor)));

    /// <summary>Steps of the ray, and of the ray to the sun at each of them.</summary>
    public static (int Steps, int Light) Steps(string id, string quality)
    {
        var steps = id == "venus" ? quality switch { "hoch" => 52, "mittel" => 42, _ => 34 } : quality switch { "hoch" => 64, "mittel" => 50, _ => 38 };
        return (steps, quality == "niedrig" ? 2 : 3);
    }

    /// <summary>Radical inverse: evenly spread numbers 0…1.</summary>
    internal static double Halton(int i, int b)
    {
        double f = 1, r = 0;
        for (; i > 0; i /= b)
        {
            f /= b;
            r += f * (i % b);
        }
        return r;
    }

    private void Set(Row row, double x, double y, double z, double w) => Rows[(int)row] = new Vector4((float)x, (float)y, (float)z, (float)w);
    private void Set(Row row, in DVec3 v, double w) => Set(row, v.X, v.Y, v.Z, w);
    private void Set(Row row, double[] v, double w) => Set(row, v[0], v[1], v[2], w);

    /// <summary>Once per picture while <see cref="Clouds.Enabled"/>.</summary>
    /// <param name="aspect">Width of the picture by its height, as in the projection.</param>
    /// <param name="march">Size of the picture of the march.</param>
    /// <param name="sum">Height of the picture of the sum.</param>
    /// <param name="mapWidth">Width of the map of the body in pixels.</param>
    /// <param name="seconds">uTime.</param>
    public void Update(double aspect, (int W, int H) march, int sum, int mapWidth, double seconds)
    {
        var id = clouds.Id!;
        var body = g.World.Ref;
        var look = CloudLooks.Find(id)!;
        var gas = GasLooks.Get(id);
        var p = g.World.Camera;
        var pixel = 2 * Math.Tan(g.View.Fov * Math.PI / 360) / sum;
        Shape(look);
        Place(p, body, look, gas, pixel, seconds);
        Colours(look, gas, body.Atmo!, pixel, mapWidth);
        var (steps, light) = Steps(id, g.Settings.Quality);
        Set(Row.TileN, gas.N, steps);
        Set(Row.TileA, gas.A, light);
        Marks(id);
        _frame++;
        var n = _frame % 16 + 1;
        Rows[(int)Row.North].W = _frame % 64;
        Set(Row.Jitter, Halton(n, 2) - 0.5, Halton(n, 3) - 0.5, march.W, march.H);
        Past(p, aspect);
        Front(id, look);
    }

    private void Shape(CloudLook v)
    {
        Set(Row.H, v.Floor, v.Base, v.Top, v.Cover);
        Set(Row.H2, v.H0, v.H1, v.Tower, v.Soft);
        Set(Row.D, v.D1, v.D2, v.Ext, v.Haze);
        Set(Row.K3, 1 / v.P1, 1 / v.P2, 1 / v.Pc, v.Rel);
    }

    private static double Fraction(double a, double period)
    {
        var x = a / period;
        return x - Math.Floor(x);
    }

    /// <summary>Where the camera is in the map, in the tiles and in the noise.</summary>
    private void Place(in DVec3 p, BodyDef body, CloudLook v, GasLook gas, double pixel, double seconds)
    {
        var at = CloudField.Locate(p, body.Flat);
        double R = body.R, cos = Math.Max(0.05, Math.Cos(at.Lat)), P1 = v.P1, P2 = v.P2 * 10;
        Set(Row.C1, Fraction(p.X, P1), Fraction(p.Y, P1), Fraction(p.Z, P1), p.Length - g.EllipsoidRadius(p));
        // Ten periods: the finest octave, 4.3 times as fine, stays continuous when it wraps around.
        Set(Row.C2, Fraction(p.X, P2) * 10, Fraction(p.Y, P2) * 10, Fraction(p.Z, P2) * 10, R);
        var shift = GasField.Shift(gas, at.V, CloudField.Brightness * 2);
        Set(Row.Uv, at.U, at.V, shift.X, shift.Y);
        var cell = clouds.Field.Cell(at, body, v);
        Set(Row.J, 1 / (2 * Math.PI * R * cos), -1 / (Math.PI * R), cell.X - Math.Floor(cell.X), cell.Y - Math.Floor(cell.Y));
        Set(Row.LodK, pixel * gas.N[2] * TileSize / (2 * Math.PI * R), pixel * TileSize / v.Pc, pixel * NoiseSize / v.P1, pixel * NoiseSize / v.P2);
        Set(Row.Up, clouds.Up, v.Far);
        Set(Row.East, clouds.East, clouds.Fade);
        Set(Row.North, clouds.North, 0);
        Set(Row.Streak, at.Lon * VenusStreaks.Radius, at.Lat * VenusStreaks.Radius, 1 / cos, 0);
        Rows[(int)Row.MieAbs].W = (float)GasField.Drift(seconds);
    }

    private void Colours(CloudLook v, GasLook gas, AtmoParams air, double pixel, int mapWidth)
    {
        Set(Row.Sun, clouds.Sun, v.Cir);
        Set(Row.Sky, clouds.Sky, v.CirH);
        Set(Row.Hi, v.Hi, v.Anv);
        Set(Row.Lo, v.Lo, gas.Saturation);
        Set(Row.Deep, v.Deep, mapWidth > 5000 ? 4 : 2);
        Set(Row.Air, v.Air, pixel);
        Set(Row.Rayleigh, air.Rayleigh, gas.Shear);
        Set(Row.Mie, air.Mie, gas.Jets);
        Set(Row.MieAbs, air.MieAbs, Rows[(int)Row.MieAbs].W);
        Set(Row.Haze, air.HR, air.HM, air.G, CloudField.Brightness);
        Set(Row.Amp, gas.Amp, 0);
        Set(Row.GasLo, gas.Lo, 0);
        Set(Row.GasHi, gas.Hi, 0);
        Set(Row.GasGain, gas.Gain, 0);
    }

    /// <summary>Lightning and the clearing around the herd, relative to the camera.</summary>
    private void Marks(string id)
    {
        var camera = g.World.Camera;
        Set(Row.Flash0, clouds.Flashes[0].Pos - camera, clouds.Flashes[0].W);
        Set(Row.Flash1, clouds.Flashes[1].Pos - camera, clouds.Flashes[1].W);
        var field = clouds.Field;
        if (id == "jupiter" && field.ClearingR > 0) Set(Row.Clearing, field.ClearingPos - camera, field.ClearingR);
        else Set(Row.Clearing, 0, 0, 0, -1e9);
    }

    /// <summary>Where the last picture was taken, and how much of the sum it may keep.</summary>
    private void Past(in DVec3 p, double aspect)
    {
        var delta = p - _prevCamera;
        Blend = clouds.Fresh || delta.Length > 5e4 ? 1 : Warmth < 12 ? 1.0 / (1 + Warmth) : 0.085;
        Set(Row.PrevX, _prevX, Blend);
        Set(Row.PrevY, _prevY, 0);
        Set(Row.PrevW, _prevW, 0);
        Set(Row.Delta, delta, 0);
        Warmth = clouds.Fresh ? 0 : Warmth + 1;
        clouds.Fresh = false;
        _prevCamera = p;
        var cot = 1 / Math.Tan(g.View.Fov * Math.PI / 360);
        _prevX = DVec3.UnitX.Rotate(g.View.Quat) * (cot / aspect);
        _prevY = DVec3.UnitY.Rotate(g.View.Quat) * cot;
        _prevW = (-DVec3.UnitZ).Rotate(g.View.Quat);
    }

    /// <summary>Haze in front of the scene, and the distance from which on it lies behind all clouds.</summary>
    private void Front(string id, CloudLook v)
    {
        Haze = v.Ext * clouds.Here * 0.8 + v.Haze;
        // The floaters stand out in haze, too.
        OverlayHaze = id == "jupiter" ? Math.Min(Haze, 8e-5) : Haze;
        var deck = GasLooks.Get(id).Deck;
        var objects = clouds.AboveAll ? Math.Max(100, Math.Min(9e4, (clouds.Altitude - deck) * 0.9)) : 9e4;
        Set(Row.Haze2, Haze, objects, OverlayHaze, clouds.OverlayZ);
    }
}
