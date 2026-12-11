using System.ComponentModel;
using System.Diagnostics;
using BuildMonitor.Core.Models;
using BuildMonitor.Core.Rules;
using BuildMonitor.Infrastructure.LocalBuild;

namespace BuildMonitor.Infrastructure.Services;

/// <summary>
/// Checks before a run host starts (listen-URL isolation between projects, ports already bound on this machine)
/// and how its start attempt ended (it listened, or failed at startup and must not be crash-restarted).
/// </summary>
internal sealed partial class ProjectRuntime
{
    private bool runAttemptReachedListening;
    private string? runAttemptFatalStartupError;

    private void BeginHostStartAttempt()
    {
        runAttemptReachedListening = false;
        runAttemptFatalStartupError = null;
    }

    private void NoteHostReachedListening() => runAttemptReachedListening = true;

    private void NoteFatalStartupLine(string line) => runAttemptFatalStartupError ??= line.Trim();

    /// <summary>
    /// The attempt exited before it listened and with a fatal startup error. The output lines can arrive after
    /// the exit event, so the attempt's whole output is checked as well as the lines already seen.
    /// </summary>
    private bool HostFailedAtStartup(string runOutput) =>
        RunHostLifecyclePolicy.FailedAtStartup(
            runAttemptReachedListening,
            runAttemptFatalStartupError is not null
                || DotNetRunOutputParser.FindFatalStartupLine(runOutput) is not null);

    private bool TryPrepareIsolatedListenUrls(ProjectRunContext captured, out ProjectRunContext context)
    {
        context = captured;
        var peersForProject = peers?.GetPeers(captured.ProjectId) ?? [];
        var decision = ProjectPortIsolation.Decide(
            captured.ApplicationUrlOverride,
            captured.ProfileListenUrls,
            peersForProject);
        if (!decision.CanStart)
        {
            var peerName = decision.BlockingPeer?.DisplayName ?? "another project";
            notifyUser?.Invoke(
                captured.ProjectId,
                $"Port in use — {captured.DisplayName}",
                $"Port {decision.BlockingPort} is already used by '{peerName}'. " +
                "This project was not started and no launchSettings.json files were changed. " +
                "Set a distinct Application URL (for example https://localhost:44349) in Settings.",
                UserNotificationKind.Error,
                UserNotificationCategory.Error);
            return false;
        }

        if (!string.Equals(captured.EffectiveApplicationUrl, decision.ApplicationUrl, StringComparison.Ordinal))
        {
            context = captured with { EffectiveApplicationUrl = decision.ApplicationUrl };
        }

        if (decision.PersistApplicationUrl
            && !string.IsNullOrWhiteSpace(decision.ApplicationUrl)
            && !string.Equals(Local.ApplicationUrl, decision.ApplicationUrl, StringComparison.Ordinal))
        {
            Local.ApplicationUrl = decision.ApplicationUrl;
            peers?.PersistApplicationUrl(captured.ProjectId, decision.ApplicationUrl);
            notifyUser?.Invoke(
                captured.ProjectId,
                $"Assigned site URL — {captured.DisplayName}",
                decision.ApplicationUrl,
                UserNotificationKind.Info,
                UserNotificationCategory.Info);
        }

        return true;
    }

    /// <summary>
    /// Run after this project's previous host is stopped. When another process already listens on one of the
    /// host's ports, do not start: the host would fail to bind on every attempt.
    /// </summary>
    private bool PassesHostPortPreflight(ProjectRunContext context, IReadOnlyList<string> listenUrls)
    {
        HostPortConflict? conflict;
        try
        {
            conflict = HostPortPreflight.FindConflict(
                HostPortPreflight.LocalListenPorts(listenUrls),
                TcpListenerTable.GetListeners(),
                TcpListenerTable.DescribeOwner,
                context.RootFolder);
        }
        catch (Win32Exception ex)
        {
            // The check is a safeguard; if Windows will not give the TCP table, start as before.
            Debug.WriteLine($"Port preflight skipped for {context.ProjectId}: {ex.Message}");
            return true;
        }

        if (conflict is null)
        {
            return true;
        }

        var reason = HostPortPreflight.Describe(conflict);
        lastErrorPreview = reason;
        runErrorCount = Math.Max(runErrorCount, 1);
        history.RecordHostNotStarted($"Host not started — port {conflict.Port} in use", reason);
        SetState(ProjectLifecycleState.Crashed);
        notifyUser?.Invoke(
            context.ProjectId,
            $"Port in use — {context.DisplayName}",
            reason,
            UserNotificationKind.Error,
            UserNotificationCategory.Error);
        return false;
    }
}
