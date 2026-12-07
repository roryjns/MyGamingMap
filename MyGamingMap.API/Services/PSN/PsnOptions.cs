namespace MyGamingMap.API.Services.PSN;

/// <summary>
/// Configuration for the unofficial PlayStation Network API integration.
/// Keep NPSSO out of appsettings.json and source control. In development,
/// configure it with user-secrets; in production, use a secret manager or
/// environment variable.
/// </summary>
public sealed class PsnOptions
{
    public const string SectionName = "Psn";

    public string? Npsso { get; set; }

    /// <summary>
    /// The PSN Online ID that an NPSSO update must authenticate as.
    /// This preserves the account ownership check in the previous Node service.
    /// Override through configuration if the application owner changes account.
    /// </summary>
    public string ExpectedOnlineId { get; set; } = "Eternitype_";

    /// <summary>
    /// Location of the encrypted token cache. Relative paths are resolved
    /// against the API content root and should not point inside wwwroot.
    /// </summary>
    public string TokenCachePath { get; set; } = "App_Data/psn-auth.json";

    /// <summary>
    /// Refresh the access token this many seconds before its expiry.
    /// </summary>
    public int AccessTokenRefreshBufferSeconds { get; set; } = 360;
}

public static class PsnHttpClientNames
{
    public const string Authentication = "PsnAuthentication";
    public const string Api = "PsnApi";
    public const string LegacyProfile = "PsnLegacyProfile";
}
