using BuildMonitor.Core.Models;

namespace BuildMonitor.Core.Rules;

/// <summary>
/// Central policy for whether the supervised run/watch host may be started or resumed.
/// Desired state is separate from temporary operational pause.
/// </summary>
public static class RunHostLifecyclePolicy
{
    /// <summary>
    /// Any path that would call <c>StartRunProcess</c> (auto-resume, crash recovery,
    /// post-build ensure, test restart) must pass this gate.
    /// </summary>
    public static bool MayStartOrRestartHost(DesiredRunHostState desired) =>
        desired == DesiredRunHostState.Running;

    /// <summary>
    /// After ship-check / agent rebuild pause, resume only when desired state remains Running.
    /// </summary>
    public static bool ShouldResumeHostAfterOperation(
        DesiredRunHostState desired,
        ProjectRunMode runMode) =>
        desired == DesiredRunHostState.Running && runMode != ProjectRunMode.None;

    /// <summary>
    /// Crash recovery applies only when the host is still desired Running, and never to a host that
    /// failed at startup (see <see cref="FailedAtStartup"/>): restarting it would fail the same way.
    /// </summary>
    public static bool MayApplyCrashRecovery(
        DesiredRunHostState desired,
        int exitCode,
        bool restartOnCrash,
        int restartCount,
        int maxRestartRetries,
        bool failedAtStartup) =>
        desired == DesiredRunHostState.Running
        && exitCode != 0
        && restartOnCrash
        && restartCount < maxRestartRetries
        && !failedAtStartup;

    /// <summary>
    /// A host failed at startup when it exited without ever listening and its output has a fatal startup error
    /// (port already bound, unhandled exception during start-up such as a failed database migration).
    /// A host that listened and later crashed is an ordinary crash and may be recovered.
    /// </summary>
    public static bool FailedAtStartup(bool reachedListening, bool hasFatalStartupError) =>
        !reachedListening && hasFatalStartupError;
}
