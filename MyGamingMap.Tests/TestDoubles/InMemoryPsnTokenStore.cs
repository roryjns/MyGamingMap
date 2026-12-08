using MyGamingMap.API.Services.PSN;

namespace MyGamingMap.Tests.TestDoubles;

internal sealed class InMemoryPsnTokenStore(PsnAuthTokens? initialTokens = null) : IPsnTokenStore
{
    public PsnAuthTokens? Tokens { get; private set; } = initialTokens;

    public Task<PsnAuthTokens?> LoadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Tokens);
    }

    public Task SaveAsync(
        PsnAuthTokens tokens,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Tokens = tokens ?? throw new ArgumentNullException(nameof(tokens));
        return Task.CompletedTask;
    }

    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Tokens = null;
        return Task.CompletedTask;
    }
}
