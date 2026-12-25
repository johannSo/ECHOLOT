using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Story.Missions;

/// <summary>Port of src/story/missions/mond.ts: orbit around the Earth and the Moon.</summary>
public static class Moon
{
    /// <summary>Waking the ship, trying attitude and thrust, setting course.</summary>
    public static readonly Mission M0 = new("m0", new LText("Guten Morgen", "Good Morning"),
        new Stage("boot", Boot), new Stage("lage", Attitude), new Stage("schub", Thrust), new Stage("kurs", Course));

    /// <summary>Daedalus: setting up the antenna, recovering the memory core, hearing the signal for the first time.</summary>
    public static readonly Mission M1 = new("m1", new LText("Rückseite", "The Far Side"),
        new Stage("anflug", Approach), new Stage("station", Station) { Built = "moon" }, new Stage("signal", Signal), new Stage("bericht", Report))
    {
        Place = "daedalus",
    };

    // ---------- m0 ----------

    private static async GameTask Boot(Ctx c)
    {
        var g = c.G;
        var flight = g.Get<Flight>("flight");
        if (flight is not null) flight.Locked = true;
        g.Pipeline.Fade = 0;
        Power(0);
        c.Cue("cockpit_off");
        try
        {
            await c.Delay(2.2);
            c.Title("ECHOLOT", Loc.L("1. März 2080 · 412 km über dem Pazifik", "1 March 2080 · 412 km above the Pacific"), 6);
            _ = c.S.Fade(1, 5);
            await c.Delay(3.2);
            _ = c.Talk("m0_01");
            await c.Delay(1.5);
            c.Objective(Loc.L("Bordsysteme hochfahren", "Power up the ship's systems"), Loc.L("F  gedrückt halten", "F  hold"));
            await c.Press("boot", Loc.L("Bordsysteme hochfahren", "Power up the ship's systems"), 1.3);
            c.Objective();
            c.Cue("cockpit_boot");
            double k = 0;
            await c.Until(() =>
            {
                k += c.S.Dt / 3.2;
                Power(MathX.Saturate(k));
                return k >= 1;
            });
            await c.Spoken();
        }
        finally
        {
            if (flight is not null) flight.Locked = false;
            Power(1);
        }
        c.Unlock("tech_kormoran", "pers_lot");
        await c.Say("m0_02");
        c.Unlock("pers_falk");
        await c.Delay(0.6);
        await c.Say("m0_03", "m0_04");

        void Power(double k) => g.Get<IShipView>("shipView")?.Power(k);
    }

    private static async GameTask Attitude(Ctx c)
    {
        var g = c.G;
        _ = c.Talk("m0_05");
        c.Goal(new Goal { Kind = "align", Pos = () => DVec3.Zero });
        c.Marker("goal", () => g.World.Ref.Id == "earth" ? DVec3.Zero : null, Loc.L("Erde", "Earth"));
        c.Objective(Loc.L("Die Erde ins Fenster drehen", "Turn until Earth is in the window"),
            Loc.L("MAUS  Nicken und Gieren   ·   Q  oder E  Rollen", "MOUSE  pitch and yaw   ·   Q  or E  roll"));
        await c.Hold(() => new DVec3(0, 0, -1).Rotate(g.Ship.Quat).Dot(g.Ship.Pos.Normalized()) < -0.8,
            1.4, Loc.L("Erde im Fenster", "Earth in the window"), 150);
        c.Marker("goal", null);
        c.Cue("m0_free");
        await c.Spoken();
    }

    private static async GameTask Thrust(Ctx c)
    {
        var s = c.G.Ship;
        _ = c.Talk("m0_06");
        c.Goal(new Goal { Kind = "thrust" });
        c.Objective(Loc.L("Schub geben", "Apply thrust"), Loc.L("W  vorwärts   ·   S  zurück   ·   X  Bremse", "W  forward   ·   S  back   ·   X  brake"));
        var before = s.Speed;
        await c.Hold(() => s.Throttle > 0.3 && s.Speed > before + 20, 2.2, Loc.L("Schub", "Thrust"), 120, 0);
        await c.Spoken();
    }

    private static async GameTask Course(Ctx c)
    {
        _ = c.Talk("m0_07");
        await c.Travel("moon", "daedalus", Loc.L("Kurs auf den Mond setzen", "Set course for the Moon"), depart: ["m0_08"]);
    }

    // ---------- m1 ----------

    /// <summary>
    /// Lamp at the open receiver cabinet: the cabinet lies in the shadow, the player mostly does not, so the automatic
    /// helps here. Switched by hand it stays that way.
    /// </summary>
    public static void LampOn(StorySystem s)
    {
        if (s.G.Get<IEva>("eva") is not { LampAuto: true } eva || s.RackLamp) return;
        s.RackLamp = true;
        eva.LampAuto = false;
        if (eva.Lamp) return;
        eva.Lamp = true;
        s.G.Events.Emit("lights", true);
    }

    public static void LampOff(StorySystem s)
    {
        if (s.RackLamp && s.G.Get<IEva>("eva") is { Lamp: true } eva) eva.LampAuto = true;
        s.RackLamp = false;
    }

    /// <summary>The fallen antenna lies on two dipole arms and two feet, the mast points 24° upwards.</summary>
    public static readonly PropPose Fallen = new(2.3, DQuat.FromAxisAngle(DVec3.UnitX, 1.15), 0.21);

    /// <summary>
    /// Halfway between cabinet and ladder, 3 m beside the way: known only after the landing, because the ship may stand up
    /// to 450 m away.
    /// </summary>
    public static Func<DVec3?> Beside(Ctx c)
    {
        var rack = c.Site("daedalus").At("rack", 22, 14);
        return () =>
        {
            var g = c.G;
            if (c.Eva is not { } eva || rack() is not { } r || !g.Ship.Landed || g.World.Ref.Id != "moon") return null;
            var hatch = eva.HatchPos();
            var d = r - hatch;
            var p = hatch.AddScaled(d, 0.5);
            return p.AddScaled(d.Cross(p.Normalized()).Normalized(), 3);
        };
    }

    /// <summary>Where the view goes at the first hearing.</summary>
    public static Func<DVec3?> Skyward(Ctx c)
    {
        var g = c.G;
        return () =>
        {
            // Jupiter often stands below the horizon, near the zenith or beside the sun; then the view goes across the
            // open field into the black sky in the south-west.
            var jupiter = g.World.BodyPos("jupiter");
            var p = (jupiter - g.View.Pos).Normalized();
            var up = g.View.Pos.Normalized();
            var h = p.Dot(up);
            if (h > 0.1 && h < 0.55 && p.Dot(g.World.SunDir) < 0.8) return jupiter;
            var (east, north) = MathX.EastNorth(up);
            return (up * 0.24).AddScaled(north, -0.82).AddScaled(east, -0.57) * 1e6 + g.View.Pos;
        };
    }

    private static async GameTask Approach(Ctx c)
    {
        await c.Travel("moon", "daedalus");
        c.Title(Loc.L("Rückseite", "The Far Side"), Loc.L("Mond · Krater Daedalus", "Moon · Daedalus crater"));
        _ = c.Talk("m1_01", "m1_02");
        await c.Land("daedalus", low: "m1_03", text: Loc.L("Bei der Station Daedalus landen", "Land at Daedalus station"));
        await c.Say("m1_04");
    }

    private static async GameTask Station(Ctx c)
    {
        var g = c.G;
        c.S.RackLamp = false;
        var site = c.Site("daedalus");
        var rack = site.At("rack", 22, 14);
        var posts = g.Get<IPosts>("posts");
        var keys = Loc.L("WASD  gehen   ·   LEER  springen   ·   L  Lampe", "WASD  walk   ·   LEER  jump   ·   L  lamp");
        // The antenna lies beside the way, the best place is a good twenty metres further in the open field. The machine
        // stands there already and sleeps until the way back.
        var flat = site.At("antenne_boden", 9, 2, 0);
        var lies = site.At("antenne", 9, 2, 0.5);
        var field = site.At("antenne_feld", 9, 2, 0);
        Func<DVec3?> best = () => field() is { } m ? posts?.Spot(m, 3) : null;
        var todo = posts?.Has("moon") == false;
        var fallen = todo ? c.Prop("antenne", flat, Fallen) : null;
        Schuerfer.Order(g, "moon", Beside(c), asleep: true);
        if (todo) c.Dark(() => best());
        await c.OnFoot("daedalus");
        c.Unlock("tech_anzug");
        _ = c.Talk("m1_05");
        c.Cue("m1_station");
        if (todo)
        {
            _ = c.Talk("m1_b1");
            var name = Loc.L("Umgefallene Antenne", "Fallen antenna");
            await c.GoTo("daedalus", flat, 9, Loc.L("Zur umgefallenen Antenne gehen", "Walk to the fallen antenna"), name, keys);
            await c.Use("daedalus", "post_antenne", lies, Loc.L("Antenne aufnehmen", "Pick up the antenna"), hold: 0.9, radius: 3,
                text: Loc.L("Die umgefallene Antenne aufnehmen", "Pick up the fallen antenna"), mark: name);
            fallen!.Shown = false;
            c.S.Carry.Take("antenne");
            c.On<PostEvent>("post", p =>
            {
                if (p.Kind == "placed") c.S.Carry.Drop();
            });
            await c.PlaceByEar("daedalus", new PostOrder("moon", "moon", "antenne", best, new PostSound(1, true)),
                Loc.L("Den besten Platz für die Antenne finden", "Find the best spot for the antenna"), Loc.L("Klarer Empfang", "Clear reception"));
            _ = c.Talk("m1_b2");
        }
        var cabinet = Loc.L("Empfängerschrank", "Receiver cabinet");
        await c.GoTo("daedalus", rack, 7,
            todo ? Loc.L("Zum Empfängerschrank gehen", "Walk to the receiver cabinet") : Loc.L("Zur Radiostation gehen", "Walk to the radio telescope"), cabinet, keys);
        c.Unlock("tech_daedalus");
        await c.Spoken();
        _ = c.Talk("m1_06");
        var open = Loc.L("Klappe öffnen", "Open the hatch");
        await c.Use("daedalus", "rack_door", rack, open, hold: 0.9, text: open, mark: cabinet);
        site.Api("openRack");
        LampOn(c.S);
        await c.Delay(1.6);
        await c.Use("daedalus", "rack_core", rack, Loc.L("Speicherkern ziehen", "Pull the memory core"), hold: 1.6,
            text: Loc.L("Speicherkern entnehmen", "Remove the memory core"), mark: Loc.L("Speicherkern", "Memory core"), clip: "interact");
        site.Api("takeCore");
    }

    private static async GameTask Signal(Ctx c)
    {
        var w = c.G.World;
        c.Site("daedalus").Api("state", 2);
        LampOn(c.S);
        await c.Say("m1_07");
        await c.ReceiverOn();
        c.Cue("signal_first");
        c.Source(new SoundSource { Pos = () => w.BodyPos("jupiter"), Voices = 1, Strength = 0.95, Omni = true });
        await c.Cine(Skyward(c), async () =>
        {
            await c.Delay(9.5);
            await c.Say("m1_08");
            await c.Delay(3);
            await c.Say("m1_09");
            c.Unlock("wis_signal");
        }, 0.9);
    }

    private static async GameTask Report(Ctx c)
    {
        var g = c.G;
        LampOff(c.S);
        // The prospector on the way back: whoever wants to shuts it down; the goal stays the ladder.
        if (c.Eva is { Active: true } eva)
        {
            var talks = false;
            // First the explanation, then the first blow.
            var m = Schuerfer.Order(g, "moon", Beside(c), () => talks);
            if (m is { Off: false })
            {
                c.On<MachineEvent>("machine", p =>
                {
                    if (p is { Id: "moon", Kind: "wake" } && !c.S.Radio.Heard.Contains("m1_f1"))
                    {
                        talks = true;
                        c.Talk("m1_f1").Finally(() => talks = false);
                    }
                    if (p is not { Id: "moon", Kind: "off" }) return;
                    c.Unlock("tech_schuerfer");
                    _ = c.Talk("m1_f2");
                });
                c.On<IdEvent>("say:end", p =>
                {
                    if (p.Id == "m1_f1") c.Unlock("tech_schuerfer");
                });
            }
            await c.Aboard(null, () => m is { Awake: true, Placed: true } && m.Pos.DistanceTo(eva.Pos) < 20 ? Schuerfer.Hint(g, m) : null);
        }
        await c.Delay(1);
        c.Goal(new Goal { Kind = "alt", Min = 32000 });
        Func<string?> height = () => g.Ship.Landed
            ? Loc.L("LEER  Abheben und steigen", "LEER  lift off and climb")
            : Loc.L($"Höhe {Loc.Dec(g.Ship.Alt / 1000)} von 30 km   ·   LEER  steigen", $"Altitude {Loc.Dec(g.Ship.Alt / 1000)} of 30 km   ·   LEER  climb");
        c.Objective(Loc.L("Aufsteigen, bis der Relaissatellit uns hört", "Climb until the relay satellite can hear us"), height);
        await c.Until(() => g.World.Ref.Id != "moon" || g.Ship.Alt > 30000);
        c.Objective();
        await c.Say("m1_10", "m1_11");
        c.Unlock("tech_nereus", "pers_johanna");
        await c.Delay(1.2);
        await c.Say("m1_12");
        c.Unlock("tech_horcher");
        c.Notify(Loc.L("Das innere Sonnensystem ist freigegeben. Umwege sind erlaubt.", "You are cleared for the inner solar system. Detours are allowed."));
    }
}
