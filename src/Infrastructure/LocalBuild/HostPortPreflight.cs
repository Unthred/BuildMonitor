namespace BuildMonitor.Infrastructure.LocalBuild;

public sealed record HostPortConflict(
    int Port,
    int ProcessId,
    string ProcessName,
    string? ExecutablePath,
    bool IsLeftoverFromThisProject);

/// <summary>
/// Before a host starts: is one of its local listen ports already bound by another process?
/// Kestrel fails with "address already in use" in that case, and restarting cannot help.
/// </summary>
public static class HostPortPreflight
{
    private static readonly string[] WildcardHosts = ["*", "+", "0.0.0.0", "[::]"];

    /// <summary>Distinct ports of the listen URLs that bind on this machine (loopback or wildcard host).</summary>
    public static IReadOnlyList<int> LocalListenPorts(IReadOnlyList<string> listenUrls)
    {
        var ports = new List<int>();
        foreach (var url in listenUrls)
        {
            if (TryGetLocalPort(url, out var port) && !ports.Contains(port))
            {
                ports.Add(port);
            }
        }

        return ports;
    }

    public static HostPortConflict? FindConflict(
        IReadOnlyList<int> ports,
        IReadOnlyList<TcpPortListener> listeners,
        Func<int, ListeningProcess?> describeOwner,
        string projectRootFolder)
    {
        foreach (var port in ports)
        {
            foreach (var listener in listeners)
            {
                if (listener.Port != port)
                {
                    continue;
                }

                var owner = describeOwner(listener.ProcessId);
                if (owner is null)
                {
                    // Exited since the table was read; the port is free now.
                    continue;
                }

                return new HostPortConflict(
                    port,
                    owner.ProcessId,
                    owner.ProcessName,
                    owner.ExecutablePath,
                    IsUnderFolder(owner.ExecutablePath, projectRootFolder));
            }
        }

        return null;
    }

    public static string Describe(HostPortConflict conflict)
    {
        var owner = $"{conflict.ProcessName} (PID {conflict.ProcessId})";
        if (conflict.IsLeftoverFromThisProject)
        {
            return $"Port {conflict.Port} is held by {owner}, started from {conflict.ExecutablePath}. " +
                "It is probably this project's app left running by an earlier session. " +
                $"Stop it (Stop-Process -Id {conflict.ProcessId}), then start this project again. " +
                "BuildMonitor did not start the app.";
        }

        var where = conflict.ExecutablePath is null ? string.Empty : $" ({conflict.ExecutablePath})";
        return $"Port {conflict.Port} is in use by {owner}{where}. " +
            "Free the port or set a different Application URL in Settings, then start this project again. " +
            "BuildMonitor did not start the app.";
    }

    internal static bool TryGetLocalPort(string url, out int port)
    {
        port = 0;
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        var candidate = url.Trim();
        var isWildcard = false;
        foreach (var wildcard in WildcardHosts)
        {
            var marker = "://" + wildcard + ":";
            if (candidate.Contains(marker, StringComparison.Ordinal))
            {
                candidate = candidate.Replace(marker, "://localhost:", StringComparison.Ordinal);
                isWildcard = true;
                break;
            }
        }

        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri) || uri.Port <= 0)
        {
            return false;
        }

        if (!isWildcard && !LocalPortProbe.IsLoopbackHost(uri.Host))
        {
            return false;
        }

        port = uri.Port;
        return true;
    }

    private static bool IsUnderFolder(string? path, string folder)
    {
        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(folder))
        {
            return false;
        }

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
        return Path.GetFullPath(path).StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }
}
