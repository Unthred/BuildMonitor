using System.Diagnostics;
using System.Text;

namespace BuildMonitor.Infrastructure.LocalBuild;

public sealed class SupervisedProcess : IDisposable
{
    private readonly StringBuilder output = new();
    private Process? process;

    public string ProjectId { get; }
    public string CommandLine { get; private set; } = string.Empty;
    public bool IsRunning => ProcessLiveness.IsRunning(Volatile.Read(ref process));
    public int? ProcessId => ProcessLiveness.RunningProcessId(Volatile.Read(ref process));
    public string Output => output.ToString();

    public event Action<string, int>? Exited;
    public event Action<string>? OutputLineReceived;

    public SupervisedProcess(string projectId) => ProjectId = projectId;

    public void Start(
        string workingDirectory,
        IReadOnlyList<string> arguments,
        Action<ProcessStartInfo>? configure = null,
        string? logBanner = null)
    {
        Stop();

        CommandLine = "dotnet " + string.Join(' ', arguments);
        if (!string.IsNullOrWhiteSpace(logBanner))
        {
            lock (output)
            {
                output.AppendLine(logBanner);
            }
        }

        var psi = new ProcessStartInfo
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        var dotnetArgs = arguments.ToList();
        DotNetProcessConfigurator.Apply(psi, dotnetArgs, forLongRunningHost: true);
        configure?.Invoke(psi);

        // Published to the field only once started: IsRunning reads HasExited from timer threads,
        // and HasExited throws on a Process that has not started (or failed to start).
        var runningProcess = new Process { StartInfo = psi, EnableRaisingEvents = true };
        runningProcess.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                lock (output)
                {
                    output.AppendLine(e.Data);
                }

                OutputLineReceived?.Invoke(e.Data);
            }
        };
        runningProcess.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                lock (output)
                {
                    output.AppendLine(e.Data);
                }

                OutputLineReceived?.Invoke(e.Data);
            }
        };
        runningProcess.Exited += (_, _) =>
        {
            try
            {
                if (!runningProcess.HasExited)
                {
                    return;
                }

                var code = runningProcess.ExitCode;
                Exited?.Invoke(ProjectId, code);
            }
            catch (InvalidOperationException)
            {
                // process disposed during shutdown
            }
        };

        try
        {
            runningProcess.Start();
        }
        catch
        {
            runningProcess.Dispose();
            throw;
        }

        // A host must not outlive BuildMonitor: an orphan keeps its port and blocks the next start.
        KillOnCloseJob.Hosts?.TryAdd(runningProcess);
        Volatile.Write(ref process, runningProcess);
        runningProcess.BeginOutputReadLine();
        runningProcess.BeginErrorReadLine();
    }

    public void Stop()
    {
        // Unpublish before disposing, so state reads on other threads never see a disposed Process.
        var current = Interlocked.Exchange(ref process, null);
        if (current is null)
        {
            return;
        }

        try
        {
            ProcessTerminationHelper.StopGracefully(current);
        }
        catch
        {
            // ignore shutdown races
        }
        finally
        {
            current.Dispose();
        }
    }

    public async Task StopGracefullyAsync(CancellationToken cancellationToken = default)
    {
        var current = Interlocked.Exchange(ref process, null);
        if (current is null)
        {
            return;
        }

        try
        {
            await ProcessTerminationHelper.StopGracefullyAsync(current, cancellationToken: cancellationToken);
        }
        catch
        {
            // ignore shutdown races
        }
        finally
        {
            current.Dispose();
        }
    }

    public void Dispose() => Stop();
}
