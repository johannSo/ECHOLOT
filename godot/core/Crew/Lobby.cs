using Echolot.Core.Story.Missions;

namespace Echolot.Core.Crew;

/// <summary>Port of the lobby in src/crew/session.ts: before casting off, and on the page "crew" of the menu.</summary>
public sealed class CrewLobby(Session session, string code) : ILobby
{
    public string Code => code;
    public bool Started => session.Roster.Started;
    public bool Locked => session.Roster.Locked;
    public bool SameRoom => session.Roster.SameRoom;
    public bool Waiting => !session.Seated;
    public bool Memory => !session.Saves.CanStore;
    public Refusal? Refused => session.Refused;

    public void Name(string name) => session.Rename(name);
    public void Pick(Who? who) => session.Pick(who);
    public void Ready(bool on) => session.SetReady(on);
    public void Lock(bool on) => session.Lock(on);
    public void Room(bool on) => session.Room(on);
    public void Kick(int slot) => session.Kick(slot);
    public void CastOff(CastOff how, string? id = null) => session.CastOff(how, id);
    public Journey? Saved() => Journeys() is { Count: > 0 } all ? all[0] : null;

    public IReadOnlyList<Journey> Journeys()
    {
        var list = new List<Journey>();
        foreach (var (id, at, _, s) in session.Saves.All())
        {
            var i = MissionList.IndexOf(s.Step);
            string title = s.Done ? Loc.L("Freies Erkunden", "Free exploration") : i < 0 ? "" : MissionList.All[i].Title;
            var names = new List<string>();
            foreach (var who in CrewTables.Everybody) if (s.Crew?.Names.GetValueOrDefault(who) is { Length: > 0 } name) names.Add(name);
            list.Add(new Journey(id, s.Step, title, s.Date, s.Done, s.PlayTime, at, names));
        }
        return list;
    }
}
