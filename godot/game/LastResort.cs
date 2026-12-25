using System.Runtime.InteropServices;

namespace Echolot.Game;

/// <summary>
/// Ends the program if the engine hangs while it shuts down. Godot 4.8 does that now and then: on Wayland its event thread
/// misses the wake-up call of WaylandThread::destroy and sleeps in poll() for ever, while the main thread waits for it; and
/// the main thread has been seen waiting for the engine's worker threads, which were all asleep. The game is saved before.
/// </summary>
internal static partial class LastResort
{
    /// <summary>From the wish to quit on, in ms. Quitting normally takes 0.2 to 0.6 s.</summary>
    private const int Patience = 1700;

    private static int _armed;

    [LibraryImport("libc", EntryPoint = "_exit")]
    private static partial void ExitNow(int code);

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool TerminateProcess(nint process, uint code);

    public static void Arm(int code)
    {
        var windows = OperatingSystem.IsWindows();
        if (!windows && !OperatingSystem.IsLinux() || Interlocked.Exchange(ref _armed, 1) == 1) return;
        // Bound now: later the engine may have taken down what is needed for that.
        var end = windows ? nameof(TerminateProcess) : nameof(ExitNow);
        Marshal.Prelink(typeof(LastResort).GetMethod(end, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!);
        new Thread(() =>
        {
            Thread.Sleep(Patience);
            if (windows) TerminateProcess(-1, (uint)code); // -1 = this process
            else ExitNow(code);
        }) { IsBackground = true, Name = "Last resort" }.Start();
    }
}
