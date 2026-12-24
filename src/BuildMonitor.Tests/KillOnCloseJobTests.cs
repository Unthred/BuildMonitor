using System.Diagnostics;
using BuildMonitor.Infrastructure.LocalBuild;

namespace BuildMonitor.Tests;

[Trait("Needs", "Windows")]
public sealed class KillOnCloseJobTests
{
    private static readonly TimeSpan ExitWait = TimeSpan.FromSeconds(10);

    [Fact]
    public void Closing_the_job_ends_its_processes()
    {
        // Stands in for the tray process dying: its job handle closes and the host must not outlive it.
        using var host = StartLongRunning();
        var job = KillOnCloseJob.Create();

        Assert.True(job.TryAdd(host));
        Assert.False(host.HasExited);

        job.Dispose();

        Assert.True(host.WaitForExit(ExitWait), "Process in the job was not ended when the job closed.");
    }

    [Fact]
    public void Processes_outside_the_job_keep_running_when_it_closes()
    {
        using var other = StartLongRunning();
        try
        {
            KillOnCloseJob.Create().Dispose();

            Assert.False(other.WaitForExit(TimeSpan.FromMilliseconds(500)));
        }
        finally
        {
            other.Kill();
            other.WaitForExit();
        }
    }

    private static Process StartLongRunning() =>
        Process.Start(new ProcessStartInfo("ping.exe", "-n 60 127.0.0.1")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true
        })!;
}
