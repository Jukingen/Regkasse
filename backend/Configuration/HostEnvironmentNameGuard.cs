namespace KasseAPI_Final.Configuration;

/// <summary>
/// Fails host startup when <c>ASPNETCORE_ENVIRONMENT</c> is not one of the three names
/// <see cref="Microsoft.Extensions.Hosting.Environments"/> matches exactly.
/// Unknown names skip <c>IsProduction()</c> / <c>IsStaging()</c> locks.
/// </summary>
public static class HostEnvironmentNameGuard
{
    public const string Development = "Development";
    public const string Production = "Production";
    public const string Staging = "Staging";

    /// <summary>
    /// Throws when the host environment name is missing or not an exact allowed value.
    /// OpenAPI export skips the check.
    /// </summary>
    public static void ThrowIfUnknown(IHostEnvironment environment, bool openApiExportMode)
    {
        if (openApiExportMode)
            return;

        if (environment is null || string.IsNullOrWhiteSpace(environment.EnvironmentName))
        {
            throw new InvalidOperationException(
                "ASPNETCORE_ENVIRONMENT is missing or blank. " +
                "Allowed values are Development, Production, and Staging (exact, case-sensitive). " +
                "Production locks do not run under an unknown environment name.");
        }

        var name = environment.EnvironmentName;
        if (name is Development or Production or Staging)
            return;

        throw new InvalidOperationException(
            $"ASPNETCORE_ENVIRONMENT '{name}' is not a known host environment. " +
            "Allowed values are Development, Production, and Staging (exact, case-sensitive). " +
            "Production locks do not run under an unknown environment name.");
    }
}
