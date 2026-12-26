using System.Text.Json.Nodes;
using Echolot.Core.Game;

namespace Echolot.Core.Crew.Net;

/// <summary>What one player in the room shows: the whole state, never a difference.</summary>
/// <param name="Data">Never change it: the same object stands for everybody who reads it.</param>
/// <param name="At">Last change, own clock in ms.</param>
public sealed record PeerInfo(string Id, bool Me, JsonObject Data, double At);

public enum LinkEnd { Refused, Lost }

/// <summary>Port of Link in src/crew/types.ts: membership in a room. Called and answered only on the thread of the game.</summary>
public interface ILink
{
    /// <summary>"loop" or "lan" (packets over a relay, at home or online).</summary>
    string Kind { get; }
    string Me { get; }
    /// <summary>Adds to the own state; null deletes a key.</summary>
    void Set(JsonObject patch);
    IReadOnlyList<PeerInfo> Peers();
    bool Up { get; }
    void OnEnd(Action<LinkEnd> handler);
    void Leave();
}

/// <summary>A ship open to others (list of ships nearby).</summary>
public sealed record OpenShip(string Code, int N, int Step, string Hash);

/// <summary>Port of Net in src/crew/types.ts: a way to other players.</summary>
public interface INet
{
    string Kind { get; }
    /// <summary>Fails with <see cref="JoinRefused"/> if the room is full or the relay does not want us.</summary>
    GameTask<ILink> Join(string code);
    IReadOnlyList<OpenShip> Ships => [];
    void Announce(OpenShip? ship) { }
    void Close();
}

public sealed class JoinRefused(string reason) : Exception(reason);
