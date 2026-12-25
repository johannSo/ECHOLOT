using System.Runtime.InteropServices;

namespace Echolot.Game;

/// <summary>
/// Ends the program if the engine hangs while it shuts down. Godot 4.8 does that now and then on Wayland: its event thread
/// misses the wake-up call of WaylandThread::destroy and sleeps in poll() for ever, while the main thread waits for it. By
/// then the game is saved and everything of ours is closed, so nothing is lost.
/// </summary>
internal static partial class LastResort
{
    /// <summary>From the wish to quit on, in ms. Quitting normally takes 0.2 to 0.6 s.</summary>
    private const int Patience = 1700;

    private static int _armed;

    [LibraryImport("libc", EntryPoint = "_exit")]
    private static partial void ExitNow(int code);

    public static void Arm(int code)
    {
        if (!OperatingSystem.IsLinux() || Interlocked.Exchange(ref _armed, 1) == 1) return;
        // Bound now: later the engine may have taken down what is needed for that.
        Marshal.Prelink(typeof(LastResort).GetMethod(nameof(ExitNow), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!);
        new Thread(() =>
        {
            Thread.Sleep(Patience);
            ExitNow(code);
        }) { IsBackground = true, Name = "Last resort" }.Start();
    }
}
