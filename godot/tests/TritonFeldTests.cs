using System.Text.Json;
using Echolot.Core.Creatures;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Core.World.Sites;
using static Echolot.Tests.Golden;

namespace Echolot.Tests;

/// <summary>The clear ice of Triton and its choir against the browser version (goldens/icesites.json.gz).</summary>
public class TritonFeldTests
{
    private static readonly JsonElement Web = IceSites.Web.GetProperty("triton_feld");
    private static readonly TritonFeldPlan Plan = Build();

    private static TritonFeldPlan Build()
    {
        using var knocker = IceSites.Model("props/knocker.glb");
        return new TritonFeldPlan(Places.Get("triton_feld"), new HeightField(IceSites.Triton), knocker, Web.V("neptune"));
    }

    [Fact]
    public void Place_MatchesWeb() => RockSites.SamePlace(Web, Plan);

    [Fact]
    public void ClearIce_MatchesWeb()
    {
        var web = IceSites.Meshes(Web, "klareis")[0];
        RockSites.Same(web, Plan.Ice.Positions, Plan.Ice.Indices, "klareis");
        Near(Web.V("offset"), Plan.Offset, 1e-6, 1, "offset");
        Near(Web.V("lake"), TritonFeldPlan.Lake, 1e-9, 1, "lake");
        // Free places of the list of the shader have the strength 0.
        var foot = Web.Items("blocksOnIce").Where(b => b[3].D() > 0).ToArray();
        Assert.Equal(foot.Length, Plan.BlocksOnIce.Length);
        for (var i = 0; i < foot.Length; i++) Near(foot[i].V(), Plan.BlocksOnIce[i], 1e-6, 1, $"block {i}");
    }

    [Fact]
    public void Blocks_MatchWeb()
    {
        var web = IceSites.Meshes(Web, "schollen")[0];
        IceSites.SameIce(web, Plan.Blocks, "schollen");
        IceSites.SameNumbers(web, TritonFeldPlan.BlockLook);
    }

    [Fact]
    public void Rosettes_MatchWeb()
    {
        using var choir = Plan.MakeChoir();
        Near(Web.V("clear"), choir.Clear, 1e-6, 1, "clear");
        var colonies = Web.Items("colonies").ToArray();
        Assert.Equal(colonies.Length, Plan.Colonies.Length);
        for (var i = 0; i < colonies.Length; i++)
        {
            var c = Plan.Colonies[i];
            Near(colonies[i].V(), new DVec3(c.X, c.Z, c.Radius), 1e-6, 1, $"colony {i}");
            Near(colonies[i][3].D(), c.Strength, 1e-9);
        }
        var web = Web.Items("rosettes").ToArray();
        Assert.Equal(web.Length, choir.Rosettes.Length);
        for (var i = 0; i < web.Length; i++)
        {
            var r = choir.Rosettes[i];
            double[] ours = [r.Pos.X, r.Pos.Y, r.Pos.Z, r.Size, r.Turn, r.Variant, r.Brightness];
            for (var k = 0; k < ours.Length; k++) Near(web[i][k].D(), ours[k], 1e-6, 1, $"rosette {i}.{k}");
        }
    }

    [Fact]
    public void ThreadsAndTheirPicture_MatchWeb()
    {
        using var choir = Plan.MakeChoir();
        for (var v = 0; v < TriChoir.Variants; v++)
        {
            var web = IceSites.Meshes(Web, "choir_near" + v)[0];
            var mesh = ChoirThread.Ribbons(choir.Threads[v]);
            RockSites.Same(web, mesh["position"], mesh.Indices, $"threads {v}");
            RockSites.SameValues(web, "tangent3", mesh["along"], 4, 0, $"threads {v}", 1e-5);
            RockSites.SameValues(web, "aT", mesh["side"], 4, 0, $"threads {v}", 1e-5);
        }
        var picture = Web.GetProperty("picture");
        var strokes = ChoirAtlas.Strokes(choir.Threads).ToArray();
        Assert.Equal(picture.GetProperty("count").GetInt32(), strokes.Length);
        var some = picture.Items("some").ToArray();
        for (var i = 0; i < some.Length; i++) SameStroke(some[i], strokes[i * 197], 1e-5, $"stroke {i * 197}");
        var all = strokes.Aggregate((a, b) => new ChoirStroke(a.X0 + b.X0, a.Y0 + b.Y0, a.X1 + b.X1, a.Y1 + b.Y1, a.Width + b.Width, a.R + b.R, a.G + b.G, a.B + b.B));
        SameStroke(picture.GetProperty("sum"), all, 1e-3, "sum");

        static void SameStroke(JsonElement web, in ChoirStroke s, double tolerance, string what)
        {
            double[] ours = [s.X0, s.Y0, s.X1, s.Y1, s.Width, s.R, s.G, s.B];
            for (var k = 0; k < ours.Length; k++) Near(web[k].D(), ours[k], tolerance, 1, $"{what}.{k}");
        }
    }

    [Fact]
    public void Picture_ShowsTheThreadsInTheirSquares()
    {
        ChoirThread[] one = [new([new DVec3(-0.25, 0, 0), new DVec3(0.25, 0, 0)], 0.004, 0)];
        var pixels = ChoirAtlas.Draw([one, one]);
        Assert.Equal(1024 * 512 * 3, pixels.Length);
        // On the line: the bright core over the soft edge. Beside it: only the soft edge. Further off: nothing.
        foreach (var kind in (int[])[0, 1])
        {
            Assert.Equal(255, At(kind, 256, 256, 0));
            Assert.Equal(90, At(kind, 256, 256, 2));
            Assert.Equal(0, At(kind, 256, 260, 0));
            Assert.Equal(34, At(kind, 256, 260, 2));
            Assert.Equal(0, At(kind, 256, 270, 2));
            Assert.Equal(0, At(kind, 100, 256, 2));
        }

        int At(int kind, int x, int y, int channel) => pixels[(y * 1024 + kind * 512 + x) * 3 + channel];
    }

    [Fact]
    public void MoodWaveAndKnocker_MatchWeb()
    {
        using var tree = new TileTree(IceSites.Triton, 1);
        using var choir = Plan.MakeChoir();
        var (g, eva) = RockSites.World(Plan, tree);
        g.SetMode("eva");
        g.Pipeline.RefLum = IceSites.Light;
        g.Light.SunDir = g.World.SunDir;
        g.Light.Sun = new DVec3(0.9, 0.8, 0.7);
        Near(Web.V("sun"), g.World.SunDir, 1e-9, 1, "sun");
        var life = new TritonFeldLife(g);
        life.Start();
        var knocks = new List<double>();
        DVec3 look = Web.V("look"), eye = Plan.Anchors["klareis"] + new DVec3(9, 1.7, -2), knocker = Plan.ToWorld(Plan.Anchors["klopfer"]);
        g.Events.On<KnockEvent>("knock", e =>
        {
            Near(knocker, e.Pos, 1e-6);
            knocks.Add(g.Time);
        });
        var notes = Web.Items("notes").ToArray();
        var at = 0;
        Play(2);
        life.SetMood(CreatureMood.Silent);
        Play(3);
        Play(2, lamp: true);
        life.SetMood(CreatureMood.Calm);
        life.Knocker(true);
        Play(5);
        life.SetMood(CreatureMood.Answer);
        life.Wave();
        Play(4);
        Play(24);
        life.PackKnocker();
        Play(2);
        Play(1, away: 4000);
        Assert.Equal(notes.Length, at);
        Assert.Equal(Web.Items("knocks").Select(k => Math.Round(k.GetDouble(), 6)), knocks.Select(k => Math.Round(k, 6)));
        life.End();
        Assert.Equal(1e9, g.Pipeline.ExpMax);

        void Play(double seconds, bool lamp = false, double away = 0)
        {
            var n = (int)MathX.Round(seconds / IceSites.Frame);
            for (var i = 1; i <= n; i++)
            {
                g.Time += IceSites.Frame;
                RockSites.Stand(g, eva, Plan, eye + DVec3.UnitX * away, look, lamp);
                life.Update(IceSites.Frame, knocker);
                life.Late(IceSites.Frame, Plan, choir);
                if (i % 15 == 0) Same(notes[at++], life, choir, g.Pipeline.ExpMax);
            }
        }
    }

    private static void Same(JsonElement note, TritonFeldLife life, TriChoir choir, double exposure)
    {
        var what = $"{note.S("what")} {note.D("time"):f1}";
        JsonElement c = note.GetProperty("choir"), ice = note.GetProperty("ice"), clips = note.GetProperty("clips");
        Near(new DVec3(c.D("light"), c.D("body"), c.D("lamp")), new DVec3(choir.Light, choir.Body, choir.Lamp), 1e-9, 1, what + " light");
        Near(c.V("front"), choir.Front, 1e-6, 1, what + " front");
        Near(new DVec3(c.D("glow"), c.D("answer"), c.D("beat")), new DVec3(choir.Glow, choir.Answer, choir.Beat), 1e-9, 1, what + " glow");
        Near(c.GetProperty("origin")[0].D(), choir.Player.X, 1e-4, 1, what + " origin");
        Near(c.GetProperty("origin")[1].D(), choir.Player.Z, 1e-4, 1, what + " origin");
        Near(c.V("cam"), life.Eye, 1e-4, 1, what + " eye");
        Assert.Equal(c.D("lampOn") > 0, choir.LampOn);

        Near(ice.D("light"), life.Light, 1e-12);
        Near(ice.V("hit"), new DVec3(TritonFeldPlan.KnockerAt.X, TritonFeldPlan.KnockerAt.Z, life.Hit), 1e-9, 1, what + " hit");
        Near(ice.D("soft"), life.Soft, 1e-9, 1, what + " soft");
        Near(ice.V("neptune"), life.NeptuneDir, 1e-9, 1, what + " direction of Neptune");
        Near(ice.GetProperty("neptune")[3].D(), life.NeptuneRadius, 1e-9);
        Near(ice.V("colour"), life.NeptuneColor, 1e-9, 1, what + " colour of Neptune");
        Near(ice.V("haze"), life.Haze, 1e-9, 1, what + " haze");
        Near(note.D("exposure"), exposure, 1e-6, 1, what + " exposure");
        Near(note.D("indicator"), life.Indicator, 1e-9, 1, what + " indicator");
        Assert.Equal(note.GetProperty("knocker").GetBoolean(), life.KnockerVisible);
        SameClip("knock", life.KnockClip);
        SameClip("switch_on", life.SwitchClip);

        var near = note.Items("near").ToArray();
        for (var v = 0; v < near.Length; v++)
        {
            double[] ours = [.. choir.Close.ToArray().Where(r => r.Variant == v).SelectMany(r => new[] { r.Pos.X, r.Pos.Y, r.Pos.Z, r.Size })];
            Assert.Equal(near[v].GetArrayLength(), ours.Length);
            for (var k = 0; k < ours.Length; k++) Near(near[v][k].D(), ours[k], 1e-4, 1, $"{what} near {v}.{k}");
        }

        void SameClip(string name, double? ours)
        {
            var web = clips.GetProperty(name);
            Assert.Equal(web.ValueKind == JsonValueKind.Null, ours is null);
            // The hammer goes round: the end of its clip is also its beginning.
            if (ours is { } time) Near(0, Math.IEEERemainder(web.D() - time, TritonFeldLife.KnockLength), 1e-6, 1, $"{what} clip {name}");
        }
    }

    [Theory]
    [InlineData("onto the ice")]
    [InlineData("back to the shore")]
    public void WalkOnTheIce_ArrivesAsInTheWeb(string name) => RockSites.Walk(Web, Plan, IceSites.Triton, name);
}
