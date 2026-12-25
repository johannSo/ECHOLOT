using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Maths;
using static Echolot.Tests.Golden;

namespace Echolot.Tests;

public class MathsTests
{
    private static readonly JsonElement Core = Load("math").GetProperty("core");
    private static readonly JsonElement Three = Load("math").GetProperty("three");

    [Fact]
    public void Rng_MatchesMulberry32()
    {
        foreach (var seed in Load("rng").Items("seeds"))
        {
            var rng = new Rng(seed.GetProperty("seed").GetUInt32());
            foreach (var value in seed.Items("values")) Assert.Equal(value.D(), rng.Next());
        }
    }

    [Fact]
    public void Scalars_MatchWeb()
    {
        foreach (var r in Core.Items("clamp")) Assert.Equal(r[3].D(), MathX.Clamp(r[0].D(), r[1].D(), r[2].D()));
        foreach (var r in Core.Items("lerp")) Near(r[3].D(), MathX.Lerp(r[0].D(), r[1].D(), r[2].D()));
        foreach (var r in Core.Items("saturate")) Assert.Equal(r[1].D(), MathX.Saturate(r[0].D()));
        foreach (var r in Core.Items("smoothstep")) Near(r[3].D(), MathX.Smoothstep(r[0].D(), r[1].D(), r[2].D()));
        foreach (var r in Core.Items("damp")) Near(r[4].D(), MathX.Damp(r[0].D(), r[1].D(), r[2].D(), r[3].D()));
        foreach (var r in Core.Items("wrapPi")) Near(r[1].D(), MathX.WrapPi(r[0].D()));
        foreach (var r in Core.Items("dampVec")) Near(r.V("out"), MathX.Damp(r.V("a"), r.V("b"), r.D("rate"), r.D("dt")));
    }

    [Theory]
    [InlineData(2.5, 3)]
    [InlineData(-2.5, -2)]
    [InlineData(0.49999999999999994, 0)]
    [InlineData(-0.4, 0)]
    [InlineData(1e17, 1e17)]
    public void Round_IsJavaScripts(double x, double expected) => Assert.Equal(expected, MathX.Round(x));

    [Fact]
    public void Directions_MatchWeb()
    {
        foreach (var r in Core.Items("latLonToDir")) Near(r.V("dir"), MathX.LatLonToDir(r.D("lat"), r.D("lon")));
        foreach (var r in Core.Items("dirToLatLon"))
        {
            var (lat, lon) = MathX.DirToLatLon(r.V("dir"));
            Near(r.D("lat"), lat);
            Near(r.D("lon"), lon);
        }
        foreach (var r in Core.Items("eastNorth"))
        {
            var (east, north) = MathX.EastNorth(r.V("up"));
            Near(r.V("east"), east);
            Near(r.V("north"), north);
        }
        foreach (var r in Core.Items("lookQuat")) Near(r.Q("out"), MathX.LookQuat(r.V("fwd"), r.V("up")), 1e-9);
    }

    [Fact]
    public void Quaternions_MatchThree()
    {
        foreach (var r in Three.Items("slerp")) Near(r.Q("out"), r.Q("a").Slerp(r.Q("b"), r.D("t")));
        foreach (var r in Three.Items("multiply"))
        {
            DQuat a = r.Q("a"), b = r.Q("b");
            Near(r.Q("multiply"), a * b);
            Near(r.Q("premultiply"), b * a);
            Near(r.D("angleTo"), a.AngleTo(b));
            Near(r.D("dot"), a.Dot(b));
        }
        foreach (var r in Three.Items("invert")) Near(r.Q("out"), r.Q("a").Inverse());
        foreach (var r in Three.Items("normalize")) Near(r.Q("out"), r.Q("a").Normalized());
        foreach (var r in Three.Items("setFromAxisAngle")) Near(r.Q("out"), DQuat.FromAxisAngle(r.V("axis"), r.D("angle")));
        foreach (var r in Three.Items("setFromUnitVectors")) Near(r.Q("out"), DQuat.FromUnitVectors(r.V("from"), r.V("to")), 1e-9);
        foreach (var r in Three.Items("euler"))
        {
            var a = r.V("angles");
            Near(r.Q("quat"), DQuat.FromEuler(a.X, a.Y, a.Z, Enum.Parse<EulerOrder>(r.S("order"))));
        }
        foreach (var r in Three.Items("setFromRotationMatrix"))
        {
            var m = r.GetProperty("matrix");
            DVec3 Column(int i) => new(m[i * 4].D(), m[i * 4 + 1].D(), m[i * 4 + 2].D());
            Near(r.Q("out"), DQuat.FromBasis(Column(0), Column(1), Column(2)));
            var (x, y, z) = r.Q("out").ToBasis();
            Near(Column(0), x);
            Near(Column(1), y);
            Near(Column(2), z);
        }
    }

    [Fact]
    public void Vectors_MatchThree()
    {
        foreach (var r in Three.Items("applyQuaternion")) Near(r.V("out"), r.V("v").Rotate(r.Q("q")));
        foreach (var r in Three.Items("applyAxisAngle")) Near(r.V("out"), r.V("v").RotateAxisAngle(r.V("axis"), r.D("angle")));
        var checkedNames = new HashSet<string>();
        foreach (var r in Three.Items("vectors"))
        {
            DVec3 a = r.V("a"), b = r.V("b");
            double t = r.D("t"), s = r.D("s");
            foreach (var p in r.EnumerateObject())
            {
                DVec3? vector = p.Name switch
                {
                    "add" => a + b,
                    "sub" => a - b,
                    "addScaledVector" => a.AddScaled(b, s),
                    "cross" => a.Cross(b),
                    "lerp" => a.Lerp(b, t),
                    "normalize" => a.Normalized(),
                    "projectOnVector" => a.ProjectOnVector(b),
                    "projectOnPlane" => a.ProjectOnPlane(b.Normalized()),
                    "reflect" => a.Reflect(b.Normalized()),
                    _ => null,
                };
                double? number = p.Name switch
                {
                    "dot" => a.Dot(b),
                    "length" => a.Length,
                    "distanceTo" => a.DistanceTo(b),
                    "angleTo" => a.AngleTo(b),
                    _ => null,
                };
                if (vector is { } v) Near(p.Value.V(), v, what: p.Name);
                else if (number is { } n) Near(p.Value.D(), n, what: p.Name);
                else continue;
                checkedNames.Add(p.Name);
            }
        }
        Assert.True(checkedNames.Count >= 10, string.Join(' ', checkedNames));
        Assert.Equal(DVec3.Zero, DVec3.Zero.Normalized());
        Assert.Equal(DVec3.Zero, DVec3.Zero.WithLength(3));
        Assert.Equal(Math.PI / 2, DVec3.Zero.AngleTo(DVec3.UnitX));
    }
}

[Collection("Language")]
public class FormatTests
{
    [Fact]
    public void Formats_MatchWeb()
    {
        var before = Loc.Lang;
        try
        {
            foreach (var lang in new[] { Lang.De, Lang.En })
            {
                Loc.Lang = lang;
                var expected = Load("math").GetProperty("format").GetProperty(Loc.Code);
                foreach (var r in expected.Items("fmtDist")) Assert.Equal(r[1].GetString(), MathX.FormatDistance(r[0].D()));
                foreach (var r in expected.Items("fmtSpeed")) Assert.Equal(r[1].GetString(), MathX.FormatSpeed(r[0].D()));
            }
        }
        finally
        {
            Loc.Lang = before;
        }
    }
}
