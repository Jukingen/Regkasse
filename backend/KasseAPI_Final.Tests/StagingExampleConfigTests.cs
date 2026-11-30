using KasseAPI_Final.Configuration;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// Guards backend/appsettings.Staging.example.json, the template copied onto a Staging host. The example is
/// layered over the base example exactly as the host layers appsettings.json and appsettings.Staging.json.
/// </summary>
public sealed class StagingExampleConfigTests
{
    private static string BackendDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "backend", "appsettings.Staging.example.json")))
            dir = dir.Parent;

        Assert.True(dir is not null, "backend/appsettings.Staging.example.json not found above the test output folder.");
        return Path.Combine(dir!.FullName, "backend");
    }

    private static IConfigurationRoot StagingOverBase(params KeyValuePair<string, string?>[] overrides)
    {
        var backend = BackendDirectory();
        return new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(backend, "appsettings.example.json"), optional: false)
            .AddJsonFile(Path.Combine(backend, "appsettings.Staging.example.json"), optional: false)
            .AddInMemoryCollection(overrides)
            .Build();
    }

    [Fact]
    public void BackupRetention_AsWritten_PassesTheOptionsValidator()
    {
        var options = StagingOverBase().GetSection("Backup").Get<BackupOptions>()!;

        Assert.Equal(BackupRetentionPolicyMode.ReportOnly, options.RetentionPolicyMode);
        Assert.Equal(14, options.ArtifactRetentionDays);
        Assert.Null(BackupRetentionOptionsValidation.Validate(options));
    }

    [Fact]
    public void BackupRetention_WithoutAMode_IsRejected_ProvingTheTestWouldHaveCaughtTheOriginalBug()
    {
        // The example used to set ArtifactRetentionDays and leave the mode at the base default (Disabled).
        var options = StagingOverBase(new KeyValuePair<string, string?>("Backup:RetentionPolicyMode", "Disabled"))
            .GetSection("Backup").Get<BackupOptions>()!;

        var error = BackupRetentionOptionsValidation.Validate(options);

        Assert.NotNull(error);
        Assert.Contains("ArtifactRetentionDays must not be set", error);
    }
}
