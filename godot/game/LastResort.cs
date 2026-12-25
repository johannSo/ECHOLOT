using System.Reflection;
using System.Runtime.InteropServices;

namespace Echolot.Game;

/// <summary>
/// Ends the program without the engine's own shutdown, which is not dependable on Linux in Godot 4.8. Seen in native stacks:
/// - On Wayland the event thread misses the wake-up call of WaylandThread::destroy and sleeps in poll() for ever, while the
///   main thread waits for it.
/// - The main thread waits for the engine's worker threads, which are all asleep.
/// - The heap is damaged and the program aborts, in about 4 of 10 cases if the window closes 1.2 to 1.5 s after the start,
///   while the game loads. Cause unknown. Without the GTK plugin of libdecor it is rarer (1 of 8), without AccessKit not.
/// By then the game is saved and everything of ours is closed; the system takes back the rest.
/// </summary>
internal static partial class LastResort
{
    /// <summary>From the wish to quit on, in ms.</summary>
    private const int Patience = 1700;

    private static int _armed;

    [LibraryImport("libc", EntryPoint = "_exit")]
    private static partial void ExitNow(int code);

    [LibraryImport("libc", EntryPoint = "fflush")]
    private static partial int Flush(nint stream);

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool TerminateProcess(nint process, uint code);

    /// <summary>At the beginning of quitting: whatever hangs from now on, the program ends after <see cref="Patience"/>.</summary>
    public static void Arm(int code)
    {
        var windows = OperatingSystem.IsWindows();
        if (!windows && !OperatingSystem.IsLinux() || Interlocked.Exchange(ref _armed, 1) == 1) return;
        // Bound now: later the engine may have taken down what is needed for that.
        Marshal.Prelink(typeof(LastResort).GetMethod(windows ? nameof(TerminateProcess) : nameof(ExitNow), BindingFlags.NonPublic | BindingFlags.Static)!);
        new Thread(() =>
        {
            Thread.Sleep(Patience);
            if (windows) TerminateProcess(-1, (uint)code); // -1 = this process
            else ExitNow(code);
        }) { IsBackground = true, Name = "Last resort" }.Start();
    }

    /// <summary>At the end, when all is saved and closed. Returns only where the engine may shut down by itself.</summary>
    public static void Leave(int code)
    {
        if (!OperatingSystem.IsLinux()) return;
        Flush(0); // what has been printed
        ExitNow(code);
    }
}
