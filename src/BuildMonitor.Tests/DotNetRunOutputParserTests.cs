using BuildMonitor.Infrastructure.LocalBuild;

namespace BuildMonitor.Tests;

public class DotNetRunOutputParserTests
{
    [Theory]
    [InlineData("Now listening on: https://localhost:44333", "https://localhost:44333")]
    [InlineData("      Listening on http://127.0.0.1:5154", "http://127.0.0.1:5154")]
    public void TryExtractListeningUrl_parses_listening_lines(string line, string expected)
    {
        var ok = DotNetRunOutputParser.TryExtractListeningUrl(line, out var url);

        Assert.True(ok);
        Assert.Equal(expected, url);
    }

    [Theory]
    [InlineData(
        "info: Starting\r\nUnhandled exception. System.IO.IOException: Failed to bind to address https://127.0.0.1:44420: address already in use.\r\n   at Kestrel",
        "Unhandled exception. System.IO.IOException: Failed to bind to address https://127.0.0.1:44420: address already in use.")]
    [InlineData(
        "Unhandled exception. WitherbyConnect.Data.OnlineReader.OnlineReaderMigrationException: OnlineReader database migration failed.\n ---> Microsoft.Data.SqlClient.SqlException",
        "Unhandled exception. WitherbyConnect.Data.OnlineReader.OnlineReaderMigrationException: OnlineReader database migration failed.")]
    [InlineData("[11:00:00 FTL] Host terminated unexpectedly", "[11:00:00 FTL] Host terminated unexpectedly")]
    public void FindFatalStartupLine_returns_first_fatal_line(string output, string expected) =>
        Assert.Equal(expected, DotNetRunOutputParser.FindFatalStartupLine(output));

    [Theory]
    [InlineData("")]
    [InlineData("info: Now listening on: https://localhost:44333\ninfo: Application started.")]
    public void FindFatalStartupLine_returns_null_without_fatal_line(string output) =>
        Assert.Null(DotNetRunOutputParser.FindFatalStartupLine(output));

    [Fact]
    public void TryExtractListeningUrl_returns_false_for_unrelated_line()
    {
        var ok = DotNetRunOutputParser.TryExtractListeningUrl("Build succeeded.", out var url);

        Assert.False(ok);
        Assert.Empty(url);
    }

    [Fact]
    public void ParseErrorCount_ignores_msbuild_diagnostics_and_launch_settings_in_watch_output()
    {
        const string log = """
            Using launch settings from C:\src\WitherbyConnect\Properties\launchSettings.json...
            C:\src\WitherbyConnect\Pages\Index.razor(1,1): error CS8618: Required [C:\src\WitherbyConnect\app.csproj]
            Build succeeded.
                0 Warning(s)
                0 Error(s)
            info: Microsoft.Hosting.Lifetime[14]
                  Now listening on: http://localhost:5000
            """;

        Assert.Equal(0, DotNetRunOutputParser.ParseErrorCount(log));
    }
}
