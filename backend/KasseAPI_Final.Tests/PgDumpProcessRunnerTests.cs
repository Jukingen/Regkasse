using KasseAPI_Final.Services.Backup.PgDump;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class PgDumpProcessRunnerTests
{
    [Fact]
    public async Task RunAsync_Success_ReturnsExitZeroAndCapturedStreams()
    {
        using var fake = FakePgDump.Create(success: true);
        var runner = new PgDumpProcessRunner(NullLogger<PgDumpProcessRunner>.Instance);

        var result = await runner.RunAsync(Spec(fake.ExecutablePath, TimeSpan.FromSeconds(15)));

        Assert.True(result.Success, result.StdErr);
        Assert.Equal(0, result.ExitCode);
        Assert.Contains("stdout-line", result.StdOut, StringComparison.Ordinal);
        Assert.Contains("stderr-line", result.StdErr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunAsync_NonZeroExit_ReturnsFailureAndStderr()
    {
        using var fake = FakePgDump.Create(success: false);
        var runner = new PgDumpProcessRunner(NullLogger<PgDumpProcessRunner>.Instance);

        var result = await runner.RunAsync(Spec(fake.ExecutablePath, TimeSpan.FromSeconds(15)));

        Assert.False(result.Success);
        Assert.Equal(7, result.ExitCode);
        Assert.Contains("dump failed", result.StdErr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunAsync_Timeout_KillsProcessAndReturnsMinusTwo()
    {
        using var fake = FakePgDump.Create(hang: true);
        var runner = new PgDumpProcessRunner(NullLogger<PgDumpProcessRunner>.Instance);

        var result = await runner.RunAsync(Spec(fake.ExecutablePath, TimeSpan.FromMilliseconds(400)));

        Assert.False(result.Success);
        Assert.Equal(-2, result.ExitCode);
        Assert.Contains("timed out", result.StdErr, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RunAsync_MissingExecutable_ReturnsStartFailure()
    {
        var runner = new PgDumpProcessRunner(NullLogger<PgDumpProcessRunner>.Instance);
        var missing = Path.Combine(Path.GetTempPath(), "missing-pg-dump-" + Guid.NewGuid().ToString("N"));

        var result = await runner.RunAsync(Spec(missing, TimeSpan.FromSeconds(5)));

        Assert.False(result.Success);
        Assert.Equal(-1, result.ExitCode);
        Assert.False(string.IsNullOrWhiteSpace(result.StdErr));
    }

    [Fact]
    public async Task RunAsync_EmptyExecutablePath_Throws()
    {
        var runner = new PgDumpProcessRunner(NullLogger<PgDumpProcessRunner>.Instance);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            runner.RunAsync(Spec("  ", TimeSpan.FromSeconds(5))));
    }

    [Fact]
    public async Task RunAsync_Cancelled_ReturnsMinusThree()
    {
        using var fake = FakePgDump.Create(hang: true);
        var runner = new PgDumpProcessRunner(NullLogger<PgDumpProcessRunner>.Instance);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        var result = await runner.RunAsync(Spec(fake.ExecutablePath, TimeSpan.FromSeconds(30)), cts.Token);

        Assert.False(result.Success);
        Assert.Equal(-3, result.ExitCode);
        Assert.Contains("cancelled", result.StdErr, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RunAsync_HostContainingQuote_ThrowsBeforeStart()
    {
        using var fake = FakePgDump.Create(success: true);
        var runner = new PgDumpProcessRunner(NullLogger<PgDumpProcessRunner>.Instance);
        var spec = Spec(fake.ExecutablePath, TimeSpan.FromSeconds(5));
        spec = new PgDumpProcessSpec
        {
            ExecutablePath = spec.ExecutablePath,
            Host = "local\"host",
            User = spec.User,
            Password = spec.Password,
            Database = spec.Database,
            OutputFilePath = spec.OutputFilePath,
            Timeout = spec.Timeout
        };

        await Assert.ThrowsAsync<ArgumentException>(() => runner.RunAsync(spec));
    }

    private static PgDumpProcessSpec Spec(string executable, TimeSpan timeout) => new()
    {
        ExecutablePath = executable,
        Host = "127.0.0.1",
        Port = 5432,
        User = "backup",
        Password = "secret",
        Database = "regkasse",
        OutputFilePath = Path.Combine(Path.GetTempPath(), "pgdump-out-" + Guid.NewGuid().ToString("N") + ".dump"),
        Timeout = timeout,
        CompressionLevel = 6
    };

    private sealed class FakePgDump : IDisposable
    {
        public required string ExecutablePath { get; init; }
        private readonly string _directory;

        private FakePgDump(string directory) => _directory = directory;

        public static FakePgDump Create(bool success = true, bool hang = false)
        {
            var dir = Path.Combine(Path.GetTempPath(), "fake-pg-dump-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string path;
            if (OperatingSystem.IsWindows())
            {
                path = Path.Combine(dir, "pg_dump.cmd");
                var body = hang
                    ? "@echo off\r\nping -n 30 127.0.0.1 >nul\r\nexit /b 0\r\n"
                    : success
                        ? "@echo off\r\necho stdout-line\r\necho stderr-line 1>&2\r\nexit /b 0\r\n"
                        : "@echo off\r\necho dump failed 1>&2\r\nexit /b 7\r\n";
                File.WriteAllText(path, body);
            }
            else
            {
                path = Path.Combine(dir, "pg_dump.sh");
                var body = hang
                    ? "#!/bin/sh\nsleep 30\nexit 0\n"
                    : success
                        ? "#!/bin/sh\necho stdout-line\necho stderr-line 1>&2\nexit 0\n"
                        : "#!/bin/sh\necho dump failed 1>&2\nexit 7\n";
                File.WriteAllText(path, body);
                File.SetUnixFileMode(
                    path,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            return new FakePgDump(dir) { ExecutablePath = path };
        }

        public void Dispose()
        {
            try { Directory.Delete(_directory, recursive: true); } catch { }
        }
    }
}
