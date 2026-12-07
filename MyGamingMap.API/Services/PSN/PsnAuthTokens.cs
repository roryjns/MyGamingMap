namespace MyGamingMap.API.Services.PSN;

/// <summary>
/// PSN OAuth tokens and the NPSSO credential used to renew them.
/// This record is persisted only through IPsnTokenStore, which encrypts it at rest.
/// </summary>
public sealed record PsnAuthTokens(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset AccessTokenExpiresAtUtc,
    DateTimeOffset? RefreshTokenExpiresAtUtc)
{
    /// <summary>The last NPSSO successfully validated for the configured account.</summary>
    public string? Npsso { get; init; }

    /// <summary>When the stored NPSSO was last validated/refreshed.</summary>
    public DateTimeOffset? NpssoIssuedAtUtc { get; init; }
}
