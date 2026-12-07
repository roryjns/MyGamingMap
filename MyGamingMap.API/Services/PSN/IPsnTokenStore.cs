namespace MyGamingMap.API.Services.PSN;

public interface IPsnTokenStore
{
    Task<PsnAuthTokens?> LoadAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(
        PsnAuthTokens tokens,
        CancellationToken cancellationToken = default);

    Task ClearAsync(CancellationToken cancellationToken = default);
}
