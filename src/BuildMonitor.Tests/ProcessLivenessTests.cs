using System.Diagnostics;
using BuildMonitor.Infrastructure.LocalBuild;

namespace BuildMonitor.Tests;

public sealed class ProcessLivenessTests
{
    [Fact]
    [Trait("Needs", "Windows")]
    public void Disposed_process_reads_as_not_running_instead_of_throwing()
    {
        // Crash recovery disposes the old host while the log window's timer is reading it.
        // Reading HasExited on that instance threw "No process is associated with this object" and crashed the tray.
        var process = StartShortLivedProcess();
        process.WaitForExit();
        process.Dispose();

        Assert.False(ProcessLiveness.IsRunning(process));
        Assert.Null(ProcessLiveness.RunningProcessId(process));
    }

    [Fact]
    public void Process_that_never_started_reads_as_not_running()
    {
        using var process = new Process { StartInfo = new ProcessStartInfo("cmd.exe", "/c exit 0") };

        Assert.False(ProcessLiveness.IsRunning(process));
        Assert.Null(ProcessLiveness.RunningProcessId(process));
    }

    [Fact]
    public void No_process_reads_as_not_running()
    {
        Assert.False(ProcessLiveness.IsRunning(null));
        Assert.Null(ProcessLiveness.RunningProcessId(null));
    }

    [Fact]
    [Trait("Needs", "Windows")]
    public void Running_process_reports_its_id()
    {
        using var process = Process.Start(new ProcessStartInfo("ping.exe", "-n 30 127.0.0.1")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true
        })!;

        try
        {
            Assert.True(ProcessLiveness.IsRunning(process));
            Assert.Equal(process.Id, ProcessLiveness.RunningProcessId(process));
        }
        finally
        {
            process.Kill();
            process.WaitForExit();
        }
    }

    private static Process StartShortLivedProcess() =>
        Process.Start(new ProcessStartInfo("cmd.exe", "/c exit 0")
        {
            CreateNoWindow = true,
            UseShellExecute = false
        })!;
}
