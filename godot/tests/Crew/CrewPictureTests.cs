using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Ui;

namespace Echolot.Tests.Crew;

/// <summary>
/// What a crew adds to the picture: labels and markers that step aside (checks of tests/crewunit.mjs), name plates over the heads, the
/// display of a sensor head, the display on the chest and the folding seats.
/// </summary>
public class CrewPictureTests
{
    // ---------- Labels and markers ----------

    private static bool Hit(Tag q, in Area b) => q.X - q.W / 2 < b.Right && q.X + q.W / 2 > b.Left && q.Y - q.Gap - q.Up > b.Top && q.Y - q.Gap - q.Up - q.H < b.Bottom;

    /// <summary>"Beschriftungen weichen Namensschildern aus"</summary>
    [Fact]
    public void Labels_StepAsideForNamePlates()
    {
        static Tag At(double x = 0, double y = 0) => new() { X = x, Y = y, W = 120, H = 30, Gap = 20 };
        var stack = new TagStack();
        var plate = new Area(-50, 50, -60, -30);
        var alone = At();
        stack.Arrange([alone], 6, -400, 200);
        Assert.Equal(0, alone.Up);
        Assert.True(Hit(alone, plate));
        Tag b = At(), c = At(10, 4), far = At(300);
        stack.Arrange([b, c], 6, -400, 200, [plate]);
        Assert.False(Hit(b, plate) || Hit(c, plate), $"{b.Up} {c.Up}");
        Assert.True(b.Up > 0 && c.Up > 0);
        stack.Arrange([far], 6, -400, 200, [plate]);
        Assert.Equal(0, far.Up);
    }

    private sealed class Screen
    {
        public readonly PartBench Bench = new();
        public readonly Markers Markers;
        public readonly double W, H, R;
        private readonly HudSources _sources = new();

        public Screen(double w, double h, double r)
        {
            (W, H, R) = (w, h, r);
            Markers = new Markers(Bench.G, _sources);
        }

        /// <summary>A marker whose place is seen there, in px from the middle of the picture.</summary>
        public void Put(string id, string name, string kind, double x, double y)
        {
            var v = Bench.G.View;
            var scale = H / Math.Tan(v.Fov * Math.PI / 360) / 2;
            DVec3? at = v.Pos + new DVec3(x / scale * 100, -y / scale * 100, -100).Rotate(v.Quat);
            Markers.Set(id, new MarkerDef(() => at, name, kind));
        }

        public void Update(bool talking) => Markers.Update(W, H, R, talking);
        public IEnumerable<MarkerView> Own => Markers.Views.Where(v => v.Key.StartsWith("m:"));
    }

    private static bool Over(in Area a, in Area b) => a.Left < b.Right - 1 && a.Right > b.Left + 1 && a.Top < b.Bottom - 1 && a.Bottom > b.Top + 1;

    /// <summary>"Marken am rechten Rand liegen weder auf Namen, Horcher, Tasten noch aufeinander": names with notes, below them the Listener.</summary>
    [Fact]
    public void MarkersAtTheRightEdge_CoverNothing()
    {
        var s = new Screen(1280, 720, 16);
        var r = new Rng(11);
        string[] names = ["Voraus", "Steuerbord", "Bruchstück", "Kormoran", "Eis"], kinds = ["target", "goal", "ship", "crew"];
        var seen = 0;
        for (var k = 0; k < 10000; k++)
        {
            var list = (Left: 928 - 640.0, Bottom: 110 + (int)(r.Next() * 140) - 360.0);
            var top = Math.Max(302, list.Bottom + 360 + 70) - 360;
            (double Left, double Top, double Bottom)? ear = r.Next() < 0.5 ? (360, top, top + 96) : null;
            var ask = (Half: 80 + (int)(r.Next() * 80.0), Top: 105.0, Bottom: 137.0);
            (s.Markers.List, s.Markers.Ear, s.Markers.Asking) = (list, ear, ask);
            var count = 1 + (int)(r.Next() * 5);
            for (var i = 0; i < 5; i++) s.Markers.Set($"{i}", null);
            for (var i = 0; i < count; i++)
            {
                var a = (r.Next() - 0.5) * 2.6;
                s.Put($"{i}", names[(int)(r.Next() * names.Length)], kinds[(int)(r.Next() * kinds.Length)], Math.Cos(a) * 4000, Math.Sin(a) * 2500);
            }
            s.Update(true);
            var all = new List<(string Name, Area Box)>();
            foreach (var v in s.Own.Where(v => v.Edge == MarkerEdge.Right && v.Opacity > 0))
            {
                double x = v.X - 640, y = v.Y - 360, w = 16 * (1 + Math.Max(3, v.Name.Length * 0.5));
                var box = new Area(x - w, x + 8, y - 16, y + 16);
                Assert.False(Over(box, new Area(list.Left, 640, -360, list.Bottom)), $"{k}: {v.Name} on the names");
                if (ear is { } e) Assert.False(Over(box, new Area(e.Left, 640, e.Top, e.Bottom)), $"{k}: {v.Name} on the Listener");
                Assert.False(Over(box, new Area(-ask.Half, ask.Half, ask.Top, ask.Bottom)), $"{k}: {v.Name} on the prompt");
                foreach (var other in all) Assert.False(Over(box, other.Box), $"{k}: {v.Name} on {other.Name}");
                all.Add((v.Name, box));
                seen++;
            }
        }
        Assert.True(seen > 15000, $"only {seen} markers at the edge");
    }

    /// <summary>"Marken am linken Rand liegen nicht auf der Tastenliste des Kopfes", also in a small window.</summary>
    [Fact]
    public void MarkersAtTheLeftEdge_LeaveTheKeysOfTheHeadFree()
    {
        var r = new Rng(12);
        Screen[] screens = [new(1280, 720, 16), new(640, 360, 14)];
        string[] names = ["Dichteste Stelle", "Mars", "Kormoran"], kinds = ["target", "goal", "ship", "crew"];
        var seen = 0;
        for (var k = 0; k < 6000; k++)
        {
            var small = r.Next() < 0.5;
            var s = screens[small ? 1 : 0];
            var rows = 2 + (int)(r.Next() * (small ? 3 : 5));
            var bottom = s.H / 2 - s.R * (r.Next() < 0.5 ? 9.4 : 15.8);
            var keys = (Right: s.R * 9 - s.W / 2, Top: bottom - rows * s.R * 1.65, Bottom: bottom);
            var a = Math.PI + (r.Next() - 0.5) * 2.4;
            string name = names[(int)(r.Next() * names.Length)], kind = kinds[(int)(r.Next() * kinds.Length)];
            var talking = r.Next() < 0.5;
            s.Put("0", name, kind, Math.Cos(a) * 4000, Math.Sin(a) * 2500);
            s.Markers.HeadKeys = null;
            s.Update(talking);
            var before = s.Own.Single().Y - s.H / 2;
            s.Markers.HeadKeys = keys;
            s.Update(talking);
            var v = s.Own.Single();
            if (v.Edge != MarkerEdge.Left) continue;
            seen++;
            double x = v.X - s.W / 2, y = v.Y - s.H / 2;
            Assert.False(x - s.R * 0.5 < keys.Right && y + s.R > keys.Top + 1 && y - s.R < keys.Bottom - 1, $"{k}: on the keys at {x}, {y}");
            Assert.False(y < s.R * 6 - s.H / 2 && y < before, $"{k}: pushed up to the objective");
        }
        Assert.True(seen > 3000, $"only {seen} markers at the edge");
    }

    // ---------- Name plates ----------

    /// <summary>One friend on foot straight ahead, so many metres away.</summary>
    private static (PartBench Bench, Tags Tags, Member Friend) Ahead(double metres, Func<DVec3, double>? height = null)
    {
        var b = new PartBench(2, 1, body: "moon", alt: 3, height: height ?? (_ => 0));
        b.G.Add(b.Crew.Tags);
        b.Outside();
        b.Step();
        var friend = b.Crew[0];
        friend.Station = Station.None;
        friend.O2 = 1;
        friend.Body = new CrewBody { Pos = b.Ground(metres, 0), Up = b.Ground(metres, 0).Normalized() };
        var tags = (Tags)b.Crew.Tags;
        tags.Markers = new Markers(b.G, new HudSources());
        return (b, tags, friend);
    }

    private static void Look(PartBench b, Tags tags, Member friend, int frames = 40)
    {
        for (var i = 0; i < frames; i++)
        {
            var eye = b.Eva.Pos + b.Eva.Up * 1.7;
            b.G.View.Pos = eye;
            b.G.View.Quat = MathX.LookQuat((friend.Body!.Pos + b.Eva.Up * 1.7 - eye).Normalized(), b.Eva.Up);
            tags.Update(PartBench.Dt);
            tags.Late(PartBench.Dt);
        }
    }

    [Fact]
    public void NamePlate_HangsOverTheHead_AndGoesWhenNear()
    {
        var (b, tags, friend) = Ahead(30);
        Look(b, tags, friend);
        var v = tags.Views[0];
        Assert.Equal((1.0, "Jo", 1, friend.Color), (v.Opacity, v.Name, v.Rings, v.Color));
        Assert.InRange(v.X, 639, 641);
        Assert.InRange(v.Y, 300, 359);
        Assert.Equal("", v.Below.Text);
        Assert.Single(tags.Markers!.Names);
        friend.Body!.Pos = b.Ground(5, 0);
        Look(b, tags, friend);
        Assert.Equal(0, v.Opacity);
        Assert.Empty(tags.Markers.Names);
        // Near, too, when something is the matter.
        friend.O2 = 0.2;
        Look(b, tags, friend);
        Assert.Equal((1.0, true, 0.2), (v.Opacity, v.Air, v.Arc));
        Assert.Contains(v.Below.Text, (string[])["wenig Luft", "low on air"]);
        friend.O2 = 1;
        tags.Say(0, "Hierher");
        Look(b, tags, friend, 3);
        Assert.Equal("Hierher", v.Phrase);
        Look(b, tags, friend, 110);
        Assert.Null(v.Phrase);
        friend.Body.Pos = b.Ground(200, 0);
        Look(b, tags, friend);
        Assert.StartsWith("200", v.Below.Text);
    }

    [Fact]
    public void NamePlate_IsPaleBehindAHill_AndWithoutAConnection()
    {
        var hill = false;
        var (b, tags, friend) = Ahead(100, _ => hill ? 30 : 0);
        Look(b, tags, friend);
        Assert.Equal(1, tags.Views[0].Opacity);
        hill = true;
        Look(b, tags, friend, 90);
        Assert.Equal(0.45, tags.Views[0].Opacity);
        hill = false;
        friend.Gap = 4;
        Look(b, tags, friend, 90);
        Assert.Equal((0.6, true), (tags.Views[0].Opacity, tags.Views[0].Pale));
        friend.Gap = 0;
        friend.Lost = true;
        Look(b, tags, friend, 2);
        Assert.Equal(0, tags.Views[0].Opacity);
    }

    [Fact]
    public void NamePlates_NotInQuietMoments_AndAllocateNothing()
    {
        var (b, tags, friend) = Ahead(80);
        Look(b, tags, friend);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 200; i++)
        {
            tags.Update(PartBench.Dt);
            tags.Late(PartBench.Dt);
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        b.G.SetMode("cinematic");
        tags.Late(PartBench.Dt);
        Assert.False(tags.On);
        Assert.Empty(tags.Markers!.Names);
    }

    // ---------- Sensor head ----------

    [Fact]
    public void HeadDisplay_ShowsNameZoomAndKeys_AndForgetsWhatHasBeenPractised()
    {
        var b = new PartBench(3, 1);
        var head = new HeadDisplay(b.G, b.Heads);
        void Run(double seconds)
        {
            for (var i = 0; i < seconds / PartBench.Dt; i++)
            {
                b.Step();
                head.Update(PartBench.Dt, true, 16 / 9.0);
            }
        }
        // Whoever has no station sits down at the first free head: the mast.
        Assert.False(head.On);
        Run(1);
        Assert.Contains(head.Title, (string[])["2  Mast"]);
        b.Heads.Go(Head.Belly);
        Run(1);
        Assert.True(head.On && head.KeysOn);
        Assert.Contains(head.Title, (string[])["3  Bauch", "3  Belly"]);
        Assert.Equal(HeadPorts.Of(Head.Belly).Pos, head.Port);
        Assert.Matches("^1[,.]0×$", head.Zoom);
        Assert.Equal(6, head.Keys.Count);
        // After twelve seconds only what has not been used yet is left.
        b.Keys["scan"] = 1;
        Run(1);
        b.Keys.Clear();
        Run(13);
        Assert.Equal(5, head.Keys.Count);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 90; i++) head.Update(PartBench.Dt, true, 16 / 9.0);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        head.Update(PartBench.Dt, false, 16 / 9.0);
        Assert.False(head.On || head.KeysOn);
    }

    // ---------- Suit and cabin ----------

    [Fact]
    public void Badge_ShowsInitialColourAndAir()
    {
        Assert.Equal([0, 1, 1, 5, 10, 10], ((double[])[0, 0.01, 0.1, 0.5, 0.95, 1]).Select(BadgePage.Strokes));
        Assert.Equal(["Ä", "J", "", "🙂"], ((string[])["ärnst", "  jo", " ", "🙂x"]).Select(BadgePage.Initial));
        var page = new ListeningCanvas();
        BadgePage.Draw(page, "#d8433c", "Ilse", 0.5);
        var text = Assert.Single(page.Texts);
        Assert.Equal(("I", 23.0, 35.0), (text.Text, text.X, text.Y));
    }

    /// <summary>Closed, turned outwards and as big as the boxes in src/crew/cabincrew.ts.</summary>
    [Fact]
    public void FoldingSeat_IsWhole()
    {
        foreach (var (m, faces, low, high) in new[] { (FoldingSeat.Cloth(), 2 * 6 * 7 * 7 * 2 + 2 * 12 * 1, -0.88, -0.2), (FoldingSeat.Steel(), 7 * 12, -1.31, -0.25) })
        {
            Assert.InRange(m.Indices.Count / 3, faces, faces);
            double min = 9, max = -9;
            for (var i = 0; i < m.Points; i++)
            {
                var p = m.Position(i);
                Assert.True(Math.Abs(p.X) <= 0.221 && Math.Abs(p.Z) < 0.4, $"{p}");
                (min, max) = (Math.Min(min, p.Y), Math.Max(max, p.Y));
            }
            Assert.InRange(min, low - 0.02, low + 0.02);
            Assert.InRange(max, high - 0.06, high + 0.06);
            for (var t = 0; t < m.Indices.Count; t += 3)
            {
                DVec3 a = m.Position(m.Indices[t]), b = m.Position(m.Indices[t + 1]), c = m.Position(m.Indices[t + 2]);
                var n = m.Indices[t] * 3;
                var normal = new DVec3(m.Normals[n], m.Normals[n + 1], m.Normals[n + 2]);
                Assert.Equal(1, normal.Length, 5);
                Assert.True((b - a).Cross(c - a).Dot(normal) > 0, $"triangle {t / 3} is turned inside out");
            }
        }
    }
}
