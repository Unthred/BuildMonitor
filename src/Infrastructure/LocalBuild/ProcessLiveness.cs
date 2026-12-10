using System.Diagnostics;

namespace BuildMonitor.Infrastructure.LocalBuild;

/// <summary>
/// Reads whether a <see cref="Process"/> is still running without throwing. Timer and UI threads read host state
/// while crash recovery replaces the host on another thread, so the instance they read may have just been
/// disposed, or may never have started. <see cref="Process.HasExited"/> throws
/// <see cref="InvalidOperationException"/> in both cases; for a state read both mean "not running".
/// </summary>
public static class ProcessLiveness
{
    public static bool IsRunning(Process? process) => RunningProcessId(process) is not null;

    public static int? RunningProcessId(Process? process)
    {
        if (process is null)
        {
            return null;
        }

        try
        {
            return process.HasExited ? null : process.Id;
        }
        catch (InvalidOperationException)
        {
            // Disposed by a concurrent Stop() or never started: no process is associated, so it is not running.
            return null;
        }
    }
}
