using BuildMonitor.Infrastructure.LocalBuild;

namespace BuildMonitor.Tests;

public sealed class SupervisedProcessTests
{
    [Fact]
    public void Failed_start_leaves_no_unstarted_process_behind()
    {
        using var supervised = new SupervisedProcess("p1");
        var missingFolder = Path.Combine(Path.GetTempPath(), "bm-missing-" + Guid.NewGuid().ToString("N"));

        Assert.ThrowsAny<Exception>(() => supervised.Start(missingFolder, ["--version"]));

        // Before the fix these threw "No process is associated with this object" and,
        // read from the listen-URL poll timer, crashed the host.
        Assert.False(supervised.IsRunning);
        Assert.Null(supervised.ProcessId);
    }
}
