using System.Net;
using System.Net.Sockets;
using BuildMonitor.Infrastructure.LocalBuild;

namespace BuildMonitor.Tests;

public sealed class HostPortPreflightTests
{
    private const string ProjectRoot = @"C:\src\WitherbyConnect-LogCheck";

    [Fact]
    public void LocalListenPorts_keeps_loopback_and_wildcard_ports_once()
    {
        var ports = HostPortPreflight.LocalListenPorts(
        [
            "https://localhost:44420",
            "http://127.0.0.1:5250",
            "http://[::1]:5250",
            "http://*:5300",
            "http://+:5301",
            "https://build.example.com:443",
            "not a url"
        ]);

        Assert.Equal([44420, 5250, 5300, 5301], ports);
    }

    [Fact]
    [Trait("Needs", "Windows")]
    public void FindConflict_marks_an_app_from_this_project_folder_as_leftover()
    {
        // The 23 Nov host: started from this project's bin folder and still holding its port.
        var conflict = HostPortPreflight.FindConflict(
            [44420, 5250],
            [new TcpPortListener(80, 4), new TcpPortListener(44420, 60036)],
            pid => new ListeningProcess(pid, "WitherbyConnect", ProjectRoot + @"\bin\Debug\net10.0\WitherbyConnect.exe"),
            ProjectRoot);

        Assert.NotNull(conflict);
        Assert.Equal(44420, conflict.Port);
        Assert.Equal(60036, conflict.ProcessId);
        Assert.True(conflict.IsLeftoverFromThisProject);
        Assert.Contains("Stop-Process -Id 60036", HostPortPreflight.Describe(conflict));
    }

    [Theory]
    [InlineData(@"C:\src\WitherbyConnect-LogCheck2\bin\Debug\net10.0\WitherbyConnect.exe")]
    [InlineData(@"C:\Program Files\Other\other.exe")]
    [InlineData(null)]
    public void FindConflict_does_not_treat_other_folders_as_leftover(string? executablePath)
    {
        var conflict = HostPortPreflight.FindConflict(
            [44420],
            [new TcpPortListener(44420, 77)],
            pid => new ListeningProcess(pid, "other", executablePath),
            ProjectRoot);

        Assert.NotNull(conflict);
        Assert.False(conflict.IsLeftoverFromThisProject);
        Assert.Contains("set a different Application URL", HostPortPreflight.Describe(conflict));
    }

    [Fact]
    public void FindConflict_ignores_free_ports_and_owners_that_have_exited()
    {
        Assert.Null(HostPortPreflight.FindConflict(
            [44420],
            [new TcpPortListener(5250, 1)],
            pid => new ListeningProcess(pid, "x", null),
            ProjectRoot));

        Assert.Null(HostPortPreflight.FindConflict(
            [44420],
            [new TcpPortListener(44420, 1)],
            _ => null,
            ProjectRoot));
    }

    [Fact]
    [Trait("Needs", "Windows")]
    public void TcpListenerTable_reports_a_loopback_listener_and_its_owner()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var listeners = TcpListenerTable.GetListeners();

        Assert.Contains(new TcpPortListener(port, Environment.ProcessId), listeners);
        Assert.Equal(Environment.ProcessId, TcpListenerTable.DescribeOwner(Environment.ProcessId)?.ProcessId);
    }
}
