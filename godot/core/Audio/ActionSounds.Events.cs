using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Audio;

/// <summary>Prospectors, ice, storm, close lightning, things that are carried and put up.</summary>
public sealed partial class ActionSounds
{
    /// <summary>The ring of dust is a clock: its front passes 10 m / 9 m/s after the file begins. Who is closer hears it from a later point.</summary>
    private const double RingAt = 10.0 / 9, RingSpeed = 9;

    private static readonly double[] KnockTimes = [0, 0.3, 0.65], BlowGains = [0.85, 0.95, 1.15];
    private static readonly string[] Blows = ["schuerfer_blow_1", "schuerfer_blow_2", "schuerfer_blow_3"];

    /// <summary>Three distant blows through the rock, before the machine can be seen (Mars).</summary>
    public void Knocks(DVec3? pos, double gain = 1)
    {
        for (var i = 0; i < 3; i++) World(Blows[i], pos, gain * (i == 2 ? 1 : 0.8), 60, new Way { Delay = KnockTimes[i], Air = 0.25 });
    }

    public void Listen(Listeners on)
    {
        on.On<MachineEvent>("machine", p => Machine(p.Kind, p.N, p.Pos));
        on.On("scan:jam", Jam);
        on.On<PropEvent>("prop", Carry);
        on.On<PostEvent>("post", Post);
        on.On<IceEvent>("ice", p => Ice(p.Kind, p.Big == true, p.Pos, p.Calm == true));
        on.On<StormEvent>("storm", p => Storm(p.Kind, p.N));
        on.On("jolt", Struck);
        on.On("mode", Leave);
        on.On("ref", Leave);
    }

    /// <summary>What sounded at a place does not come along.</summary>
    private void Leave()
    {
        Cut(_open);
        Cut(_fall, 0.5);
    }

    private void Fresh(string group)
    {
        if (e.Running) _ = e.Preload(group);
    }

    /// <summary>A close stroke of lightning: the power is gone for a moment.</summary>
    private void Struck()
    {
        foley.One("bolt_near", 1, Random(0.94, 1.04), Open, 0, null, Category.Structure);
        foley.Dark(1.5);
        foley.One("switch", 0.7, 0.8, Open, 0, e.Now + 1.5, Category.Cabin);
        foley.One("spool_up", 0.3, 1.7, Open, 0, e.Now + 1.52, Category.Cabin);
    }

    /// <summary>A load in the hands (src/story/carry.ts).</summary>
    private void Carry(PropEvent p)
    {
        Fresh("build");
        foley.One("suit_cloth", 0.45, 0.95);
        if (p.Kind == "take") foley.One("post_take", 0.6, 1.1);
        else if (p.Pos is not null) World("post_set", p.Pos, 0.7, 10, new Way { Ground = 0.5 });
    }

    private void Post(PostEvent p)
    {
        switch (p.Kind)
        {
            case "start":
                Fresh("build");
                foley.One("suit_cloth", 0.5, 0.9);
                break;
            case "placed":
                foley.One("post_set", 0.85);
                World("post_set", p.Pos, 0.5, 10, new Way { Ground = 0.6 });
                break;
            case "taken":
                foley.One("post_take", 0.8);
                break;
        }
    }

    private void Jam()
    {
        if (e.Now - _jamT < 0.25) return;
        _jamT = e.Now;
        Charge = 0;
        Loop("beam_hit_loop", 0, t: 0.02);
        Loop("scan_loop", 0, t: 0.02);
        foley.One("beam_jam", 0.9, Random(0.97, 1.03));
    }

    private void Machine(string kind, int? n, DVec3 pos)
    {
        var t = e.Now;
        switch (kind)
        {
            case "wake":
                Fresh("machine");
                World("schuerfer_anchor", pos, 0.45, 18, new Way { Rate = 1.12 });
                break;
            case "anchor":
                World("schuerfer_anchor", pos, 0.8, 12);
                break;
            case "blow":
                var i = Math.Clamp(n ?? 1, 1, 3) - 1;
                World(Blows[i], pos, BlowGains[i], 16);
                break;
            case "ring":
                Bearing(pos);
                var s = _d / RingSpeed;
                if (_d < 14) World("schuerfer_ring", pos, _d < 10.5 ? 1.1 : 0.5, 30, new Way { From = Math.Max(0, RingAt - s), Delay = Math.Max(0, s - RingAt), Air = 0.8 });
                break;
            case "listen":
                Cut(_open);
                World("schuerfer_open", pos, 1.25, 14, new Way(), _open);
                break;
            case "close":
                Cut(_open);
                World("schuerfer_close", pos, 0.8, 12, new Way { Delay = t - _hitT < 0.1 ? 0.4 : 0 });
                break;
            case "hit":
                Cut(_open, 0.05);
                _hitT = t;
                Charge = 0;
                foley.One("beam_confirm", 0.85, 1 + 0.06 * Math.Min(2, Math.Max(0, (n ?? 1) - 1)));
                World("schuerfer_hit", pos, 1, 14, new Way(), _hit);
                break;
            case "off":
                Cut(_open, 0.05);
                if (t - _hitT < 0.1) Cut(_hit, 0.05);
                World("schuerfer_off", pos, 1.1, 18);
                break;
            case "struck":
                foley.One("knock_suit");
                foley.Winded();
                break;
            case "jam":
                Jam();
                break;
        }
    }

    /// <summary>
    /// Ice in free space is silent. But the beam also reads how the surface trembles, like a laser microphone: bursting is heard in
    /// the cockpit, and only a hit comes through the hull.
    /// </summary>
    private void Ice(string kind, bool big, DVec3? pos, bool calm)
    {
        var t = e.Now;
        Bearing(pos);
        double p = _pan, d = _d, k = pos is null ? 0.7 : 1 / (1 + d / 900);
        switch (kind)
        {
            case "wave":
                Fresh("ice");
                foley.One("creak", 0.5, 0.75, Open, Random(-0.4, 0.4));
                break;
            case "spawn":
                foley.One("ui_caution", big ? 0.4 : 0.26, big ? 0.7937 : 1.0595, Open, p, null, Category.Ui);
                break;
            case "crack":
                foley.One("ice_shatter_2", 0.28 * k, 1.7, 5000, p, null, Category.Ui);
                break;
            case "break":
                foley.One("ice_shatter", (big ? 0.95 : 0.7) * k, (big ? 0.78 : 1.05) * Random(0.95, 1.05), Open, p, null, Category.Ui);
                if (d >= 170) break;
                for (var i = 0; i < 4; i++) foley.One("dust_hit", Random(0.3, 0.8), Random(0.6, 1), Open, p * 0.6 + Random(-0.3, 0.3), t + d / 75 + Random(0, 0.5));
                break;
            case "hit":
                foley.One("ice_hull", (big ? 1.1 : 0.8) * (calm ? 0.5 : 1), (big ? 0.86 : 1.1) * Random(0.96, 1.04), Open, p * 0.7);
                if (!calm) foley.One("ui_warn", 0.35, 1, Open, 0, t + 0.35);
                break;
            case "done":
                foley.One("scan_confirm", 0.6);
                break;
        }
    }

    private void Storm(string kind, int? n)
    {
        var mast = MastPlace;
        switch (kind)
        {
            case "start":
                Fresh("storm");
                _creakT = 5;
                break;
            case "anchor":
                var i = n ?? 0;
                World("anchor_set", i < ear.Anchors.Count ? ear.Anchors[i] : mast, 0.9, 14);
                break;
            case "creak":
                // Phase G: with a crew the rope itself creaks (src/crew/sound.ts), this one is only 0.3 loud then.
                World("mast_creak", mast, 1, 16);
                _creakT = Random(1, 1.8);
                break;
            case "front":
                World("mast_creak", mast, 0.8, 16, new Way { Delay = 0.8 });
                _creakT = 2.5;
                break;
            case "fall":
                World("mast_fall", mast, 1.1, 20, new Way(), _fall);
                _fellT = e.Now;
                break;
            case "impact":
                var first = _fall.Count > 0;
                Cut(_fall, 0.06);
                World("mast_hit", mast, first ? 1.1 : 0.4, 20, new Way { Rate = first ? 1 : 1.3 });
                break;
            case "raise":
                World("mast_creak", mast, 0.7, 14, new Way { Rate = 1.25 });
                foley.One("suit_cloth", 0.8, 0.85);
                World("post_set", mast, 0.8, 14, new Way { Delay = 0.7 });
                break;
        }
    }
}
