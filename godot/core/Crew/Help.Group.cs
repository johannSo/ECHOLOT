using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Crew;

/// <summary>Catching up with the group (key I), on foot and under the ice.</summary>
public sealed partial class Help
{
    private static readonly PromptOpts KeyI = new("I");

    private bool _busy, _hinted;

    /// <summary>Another one who is out in the same way as I am and does not lie.</summary>
    private bool Other(Member m) =>
        m is { Me: false, Lost: false, Away: false, Gap: < 2, Body: { } body } && body.Dive == (g.Mode == "dive") && m.Station != Station.Down;

    /// <summary>Whom I could join now, and how far away they are.</summary>
    private (Member Who, double Far)? Reach()
    {
        if (_busy || Down || _daze > 0 || Crew.Quiet || g.Ui?.MenuOpen == true || Story is { Cine: true } or { Recovering: true }) return null;
        DVec3 p;
        var wet = g.Mode == "dive";
        if (wet)
        {
            if (g.Get<Dive>("dive") is not { Active: true, Locked: false, Phase: DivePhase.Water } dive) return null;
            p = dive.Pos;
        }
        else
        {
            if (g.Mode != "eva" || Eva is not { Active: true, Locked: false, State: EvaState.Ground } eva) return null;
            p = eva.Pos;
        }
        Member? best = null;
        var near = double.PositiveInfinity;
        for (var i = 0; i < Crew.Members.Count; i++)
        {
            var m = Crew.Members[i];
            if (!Other(m)) continue;
            var d = m.Body!.Pos.DistanceTo(p);
            if (d >= near) continue;
            near = d;
            best = m;
        }
        if (best is null || near is < HelpRules.Group or > 2e4) return null;
        if (!wet && g.Get<Machines>("machines") is { } machines)
        {
            foreach (var x in machines.List) if (x.Placed && x.Awake && !x.Off && x.Pos.DistanceTo(p) < HelpRules.Machine) return null;
        }
        return (best, near);
    }

    public bool Join()
    {
        if (Reach() is not { } to) return false;
        _ = Jump(to.Who);
        return true;
    }

    private void Together()
    {
        var far = Reach();
        if (far is not null && g.Input.Pressed("group")) Join();
        // Only a hint when somebody is really left behind.
        var hint = far is { Far: > 120 };
        if (hint == _hinted) return;
        _hinted = hint;
        g.Ui?.Prompt("gruppe", hint ? Loc.L("Zur Gruppe", "To the group") : null, hint ? KeyI : null);
    }

    private async GameTask Jump(Member to)
    {
        var eva = Eva;
        var dive = g.Get<Dive>("dive");
        var mode = g.Mode;
        var wet = mode == "dive";
        _busy = true;
        Lock(true);
        try
        {
            await Fade(0, 0.4);
            if (Find(to.Slot) == to && to.Body is { } body && g.Mode == mode && body.Dive == wet && !to.Lost)
            {
                if (wet) Beside(dive!, body);
                else Behind(eva!, body);
                g.Pipeline.ResetExposure = true;
            }
            if (eva is not null) await eva.Run(0.25);
        }
        finally
        {
            Lock(false);
            _busy = false;
        }
        await Fade(1, 0.5);

        void Lock(bool on)
        {
            if (wet) dive!.Locked = on;
            else eva!.Locked = on;
        }
    }

    private GameTask Fade(double to, double seconds)
    {
        if (g.Ui is { } ui) return ui.Fade(to, seconds);
        return to < 1 && Eva is { } eva ? eva.Run(seconds) : GameTask.Completed;
    }

    /// <summary>Under the ice up to 6 m behind the other capsule, if there is water.</summary>
    private static void Beside(Dive dive, CrewBody body)
    {
        var f = new DVec3(body.Fwd.X, 0, body.Fwd.Z).Normalized();
        var d = Math.Min(6, dive.Clear(body.Pos, -f, 7.5) - 1.5);
        if (d > 3) dive.Put(body.Pos.AddScaled(f, -d), Math.Atan2(f.X, -f.Z));
    }

    /// <summary>On foot 3 m behind, with the same view.</summary>
    private static void Behind(Eva eva, CrewBody body)
    {
        var up = body.Pos.Normalized();
        var f = body.Face.AddScaled(up, -body.Face.Dot(up)).Normalized();
        eva.SetPose(body.Pos.AddScaled(f, -3));
        eva.Fwd = eva.Face = f;
        eva.Pitch = -0.05;
    }
}
