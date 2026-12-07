using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

namespace MyGamingMap.API.Services.PSN;

/// <summary>
/// Stores the PSN token pair in an encrypted file outside the web root.
/// The ASP.NET Core Data Protection key ring must be persisted across
/// application restarts, especially in production deployments.
/// </summary>
public sealed class ProtectedFilePsnTokenStore : IPsnTokenStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly string _filePath;
    private readonly IDataProtector _protector;
    private readonly ILogger<ProtectedFilePsnTokenStore> _logger;

    public ProtectedFilePsnTokenStore(
        IDataProtectionProvider dataProtectionProvider,
        IOptions<PsnOptions> options,
        IWebHostEnvironment environment,
        ILogger<ProtectedFilePsnTokenStore> logger)
    {
        var configuredPath = options.Value.TokenCachePath;
        if (string.IsNullOrWhiteSpace(configuredPath))
            throw new InvalidOperationException("Psn:TokenCachePath cannot be empty.");

        _filePath = Path.IsPathRooted(configuredPath)
            ? configuredPath
            : Path.Combine(environment.ContentRootPath, configuredPath);

        _filePath = Path.GetFullPath(_filePath);
        _protector = dataProtectionProvider.CreateProtector(
            "MyGamingMap.PSN.TokenCache.v1");
        _logger = logger;
    }

    public async Task<PsnAuthTokens?> LoadAsync(
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_filePath))
            return null;

        string protectedPayload;
        try
        {
            protectedPayload = await File.ReadAllTextAsync(_filePath, cancellationToken);
        }
        catch (FileNotFoundException)
        {
            // The cache may have been cleared between File.Exists and ReadAllTextAsync.
            return null;
        }

        string json;
        try
        {
            json = _protector.Unprotect(protectedPayload);
        }
        catch (CryptographicException)
        {
            _logger.LogWarning(
                "The stored PSN token cache could not be decrypted. It will be discarded.");
            TryDeleteCache();
            return null;
        }

        PsnAuthTokens? tokens;
        try
        {
            tokens = JsonSerializer.Deserialize<PsnAuthTokens>(json, JsonOptions);
        }
        catch (JsonException)
        {
            _logger.LogWarning(
                "The stored PSN token cache is invalid. It will be discarded.");
            TryDeleteCache();
            return null;
        }

        if (tokens is null ||
            string.IsNullOrWhiteSpace(tokens.AccessToken) ||
            string.IsNullOrWhiteSpace(tokens.RefreshToken))
        {
            _logger.LogWarning(
                "The stored PSN token cache is incomplete. It will be discarded.");
            TryDeleteCache();
            return null;
        }

        return tokens;
    }

    public async Task SaveAsync(
        PsnAuthTokens tokens,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tokens);

        var directory = Path.GetDirectoryName(_filePath)
            ?? throw new InvalidOperationException("The PSN token cache path has no parent directory.");

        Directory.CreateDirectory(directory);

        var json = JsonSerializer.Serialize(tokens, JsonOptions);
        var protectedPayload = _protector.Protect(json);
        var temporaryPath = $"{_filePath}.{Guid.NewGuid():N}.tmp";

        try
        {
            await File.WriteAllTextAsync(
                temporaryPath,
                protectedPayload,
                cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, _filePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        TryDeleteCache();
        return Task.CompletedTask;
    }

    private void TryDeleteCache()
    {
        try
        {
            if (File.Exists(_filePath))
                File.Delete(_filePath);
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "Could not remove the invalid PSN token cache.");
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning(ex, "Could not remove the invalid PSN token cache.");
        }
    }
}
