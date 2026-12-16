using MyGamingMap.API.Models.DTOs;
using IGDB;
using IGDB.Models;
using System.Diagnostics;
using System.Text.Json;
using System.Runtime.ExceptionServices;
using Microsoft.Extensions.Logging;

namespace MyGamingMap.API.Services;

public class IGDBService
{
    private sealed record IGDBLookupResult(Game RawGame, IGDBGame Game);

    private sealed record IGDBMatchResult(
        List<EnrichedPlayerGame> EnrichedGames,
        IGDBBenchmarkResult BenchmarkResult);
    private readonly IGDBClient igdb;

    private readonly IGDBRequestGate requestGate;

    private readonly ILogger<IGDBService> _logger;

    private const string gameQueryFields =
        """
        age_ratings.rating_category.rating,
        age_ratings.rating_category.organization.name,
        alternative_names.name,
        collections.name,
        collections.updated_at,
        cover.image_id,
        first_release_date,
        franchises.name,
        franchises.updated_at,
        game_engines.name,
        game_engines.logo.image_id,
        game_engines.updated_at,
        game_localizations.name,
        game_modes.name,
        game_modes.updated_at,
        game_type.type,
        game_type.updated_at,
        genres.name,
        genres.updated_at,
        id,
        involved_companies.company.name,
        involved_companies.company.logo.image_id,
        involved_companies.company.updated_at,
        involved_companies.developer,
        involved_companies.publisher,
        name,
        parent_game,
        platforms.name,
        player_perspectives.name,
        player_perspectives.updated_at,
        release_dates.date,
        release_dates.platform.name,
        release_dates.release_region.region,
        release_dates.release_region.updated_at,
        screenshots.image_id,
        storyline,
        summary,
        themes.name,
        themes.updated_at,
        total_rating,
        total_rating_count,
        updated_at
        """;

    private readonly DatabaseService databaseService;
    private readonly ReviewRatingNormalizationOptions reviewRatingNormalizationOptions;

#if DEBUG
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };
#endif

    public IGDBService(
    DatabaseService databaseService,
    IConfiguration configuration,
    IGDBRequestGate requestGate,
    ILogger<IGDBService> logger)
    {
        this.databaseService = databaseService;
        this.requestGate = requestGate;
        _logger = logger;
        reviewRatingNormalizationOptions = configuration
            .GetSection(ReviewRatingNormalizationOptions.SectionName)
            .Get<ReviewRatingNormalizationOptions>() ?? new ReviewRatingNormalizationOptions();

        var clientId = configuration["IGDB:ClientId"];
        var clientSecret = configuration["IGDB:ClientSecret"];

        if (string.IsNullOrEmpty(clientId) || string.IsNullOrEmpty(clientSecret))
            throw new Exception("Missing IGDB credentials");

        igdb = IGDBClient.CreateWithDefaults(clientId, clientSecret);
    }

    public async Task<List<EnrichedPlayerGame>> GetEnrichedGames(
        List<PlayerGame> playerGames,
        CancellationToken cancellationToken = default)
    {
        var result = await GetIGDBGamesInternal(
            playerGames,
            useDatabase: true,
            cancellationToken: cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();

        // Keep raw IGDB values in PostgreSQL. Once enrichment is complete,
        // replace the in-memory DTO rating with the normalised value so every
        // downstream analytics service consumes the same adjusted score.
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        foreach (var enrichedGame in result.EnrichedGames)
        {
            if (enrichedGame.IGDBGame?.ReviewRating is not { } rawRating)
                continue;

            var releaseDate = GameMetadataService.GetReleaseDateForReviewRating(enrichedGame);
            enrichedGame.IGDBGame.ReviewRating = ReviewRatingNormalizer.Normalize(
                rawRating,
                enrichedGame.IGDBGame.ReviewCount,
                releaseDate,
                today,
                reviewRatingNormalizationOptions);
        }

        return result.EnrichedGames;
    }

    private async Task<IGDBMatchResult> GetIGDBGamesInternal(
    List<PlayerGame> playerGames,
    bool useDatabase = true,
    CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var stopwatch = Stopwatch.StartNew();
        var stageTimer = Stopwatch.StartNew();

        var originalPlayerGameCount = playerGames.Count;
        var gamesToLookup = playerGames;
        var enrichedGames = new List<EnrichedPlayerGame>();

        int databaseHits = 0;
        int nameLookups = 0;
        int conceptLookups = 0;
        int unmatchedGames = 0;
        int skippedFailedLookups = 0;

        // Stage 1: Database mapping lookup
        var databaseMatches = new List<(PlayerGame PlayerGame, long IGDBId)>();
        var unmatchedAfterDatabase = new List<PlayerGame>();

        if (useDatabase)
        {
            var databaseIdsByPlayerGame = await databaseService.GetIGDBIds(
                gamesToLookup,
                cancellationToken);

            stageTimer.Restart();

            foreach (var playerGame in gamesToLookup)
            {
                if (databaseIdsByPlayerGame.TryGetValue(playerGame, out var igdbId))
                    databaseMatches.Add((playerGame, igdbId));
                else
                    unmatchedAfterDatabase.Add(playerGame);
            }

            var databaseGameIds = databaseMatches
                .Select(x => x.IGDBId)
                .Distinct()
                .ToList();

            var databaseGames = await databaseService.GetGamesByIGDBIds(
                databaseGameIds,
                cancellationToken);

            foreach (var mapping in databaseMatches)
            {
                if (databaseGames.TryGetValue(mapping.IGDBId, out var game))
                {
                    enrichedGames.Add(new EnrichedPlayerGame
                    {
                        PlayerGame = mapping.PlayerGame,
                        IGDBGame = ConvertToIGDBGame(game)
                    });

                    databaseHits++;
                }
                else
                {
                    // A mapping exists, but its corresponding game record is missing.
                    // Allow it to be looked up again.
                    unmatchedAfterDatabase.Add(mapping.PlayerGame);
                }
            }
        }
        else
        {
            unmatchedAfterDatabase.AddRange(gamesToLookup);
        }

        _logger.LogInformation(
            "IGDB database lookup: matched {Matched}/{Total} games.",
            databaseHits,
            originalPlayerGameCount);

        // Stage 2: Remove known failures from games without usable database mappings.
        if (useDatabase && unmatchedAfterDatabase.Count > 0)
        {
            stageTimer.Restart();

            var failedLookupKeys = await databaseService.GetAndIncrementFailedLookupKeys(
                unmatchedAfterDatabase,
                cancellationToken);

            var gamesToRetry = new List<PlayerGame>(unmatchedAfterDatabase.Count);

            foreach (var playerGame in unmatchedAfterDatabase)
            {
                var lookupKey = $"{playerGame.Name}|{playerGame.Platform}";

                if (failedLookupKeys.Contains(lookupKey))
                {
                    skippedFailedLookups++;

                    enrichedGames.Add(new EnrichedPlayerGame
                    {
                        PlayerGame = playerGame,
                        IGDBGame = null
                    });
                }
                else
                {
                    gamesToRetry.Add(playerGame);
                }
            }

            unmatchedAfterDatabase = gamesToRetry;
        }

        _logger.LogInformation(
            "IGDB known unknowns: skipped {Skipped} games from unmapped candidates.",
            skippedFailedLookups);

        // Limit concurrent requests to IGDB. If one lookup fails after its
        // request-level retries, cancel sibling lookups that are queued or
        // waiting for the global request gate. Without this, thousands of
        // already-created tasks could continue issuing requests after the
        // current profile is already known to have failed.
        using var concurrencyLimiter = new SemaphoreSlim(6);
        using var lookupBatchCancellation =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Exception? lookupBatchFailure = null;
        var currentBatchCancellation = lookupBatchCancellation;

        async Task<T?> ExecuteLimited<T>(Func<CancellationToken, Task<T?>> operation)
        {
            var batchToken = currentBatchCancellation.Token;
            await concurrencyLimiter.WaitAsync(batchToken);

            try
            {
                return await operation(batchToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                Interlocked.CompareExchange(ref lookupBatchFailure, exception, null);
                currentBatchCancellation.Cancel();
                throw;
            }
            finally
            {
                concurrencyLimiter.Release();
            }
        }

        static async Task<T[]> AwaitLookupBatchAsync<T>(
            IEnumerable<Task<T>> tasks,
            Func<Exception?> getFailure)
        {
            try
            {
                return await Task.WhenAll(tasks);
            }
            catch
            {
                // Prefer the first real lookup error over the cancellation
                // exceptions raised in sibling tasks after the batch is stopped.
                var failure = getFailure();
                if (failure is not null)
                    ExceptionDispatchInfo.Capture(failure).Throw();
                throw;
            }
        }

        // Stage 3: Concept ID lookups.
        // Group games sharing a Concept ID and platform to avoid duplicate requests.
        var conceptEligibleGames = unmatchedAfterDatabase
            .Where(g => g.ConceptId.HasValue)
            .ToList();

        var unmatchedWithoutConceptId = unmatchedAfterDatabase
            .Where(g => !g.ConceptId.HasValue)
            .ToList();

        var conceptLookupGroups = conceptEligibleGames
            .GroupBy(g => new
            {
                g.ConceptId,
                g.Platform
            })
            .ToList();

        conceptLookups = conceptLookupGroups.Count;

        var conceptLookupTasks = conceptLookupGroups.Select(async group => new
        {
            PlayerGames = group.ToList(),

            IGDBGame = await ExecuteLimited(
                token => LookupByConceptId(
                    group.Key.ConceptId!.Value,
                    group.Key.Platform,
                    token))
        });

        var conceptLookupResults = await AwaitLookupBatchAsync(
            conceptLookupTasks,
            () => lookupBatchFailure);
        cancellationToken.ThrowIfCancellationRequested();

        var matchedConceptGames = 0;
        var mappingsToSave = new List<(PlayerGame PlayerGame, long IGDBId)>();

        foreach (var result in conceptLookupResults)
        {
            if (result.IGDBGame is null)
                continue;

            if (useDatabase)
            {
                await databaseService.SaveGame(
                    result.IGDBGame.RawGame,
                    cancellationToken);
            }

            foreach (var playerGame in result.PlayerGames)
            {
                if (useDatabase)
                {
                    mappingsToSave.Add((
                        playerGame,
                        result.IGDBGame.Game.IGDBId));
                }

                enrichedGames.Add(new EnrichedPlayerGame
                {
                    PlayerGame = playerGame,
                    IGDBGame = result.IGDBGame.Game
                });

                matchedConceptGames++;
            }
        }

        var unmatchedAfterConceptId = conceptLookupResults
            .Where(result => result.IGDBGame is null)
            .SelectMany(result => result.PlayerGames)
            .ToList();

        _logger.LogInformation(
            "IGDB Concept ID lookup: matched {Matched}/{Eligible} games across {Lookups} grouped lookups.",
            matchedConceptGames,
            conceptEligibleGames.Count,
            conceptLookups);

        // Stage 4: Fuzzy name + platform fallback.
        // Only games that failed Concept ID lookup, or had no Concept ID,
        // proceed to name matching.
        var gamesForNameLookup = unmatchedWithoutConceptId
            .Concat(unmatchedAfterConceptId)
            .ToList();

        nameLookups = gamesForNameLookup.Count;

        var nameLookupTasks = gamesForNameLookup.Select(async playerGame => new
        {
            PlayerGame = playerGame,

            IGDBGame = await ExecuteLimited(
                token => LookupByName(
                    playerGame.Name,
                    playerGame.Platform,
                    token))
        });

        // Reset the batch cancellation source for the independent name-fallback
        // stage. The concept stage completed successfully if execution reached here.
        var unmatchedAfterName = new List<PlayerGame>();
        var matchedByNameCount = 0;
        lookupBatchFailure = null;
        currentBatchCancellation =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using (currentBatchCancellation)
        {
            var nameLookupResults = await AwaitLookupBatchAsync(
                nameLookupTasks,
                () => lookupBatchFailure);
            cancellationToken.ThrowIfCancellationRequested();

            var matchedByName = nameLookupResults
                .Where(result => result.IGDBGame is not null)
                .ToList();
            matchedByNameCount = matchedByName.Count;

        foreach (var result in matchedByName)
        {
            if (useDatabase)
            {
                await databaseService.SaveGame(
                    result.IGDBGame!.RawGame,
                    cancellationToken);

                mappingsToSave.Add((
                    result.PlayerGame,
                    result.IGDBGame.Game.IGDBId));
            }

            enrichedGames.Add(new EnrichedPlayerGame
            {
                PlayerGame = result.PlayerGame,
                IGDBGame = result.IGDBGame!.Game
            });
        }

            unmatchedAfterName = nameLookupResults
                .Where(result => result.IGDBGame is null)
                .Select(result => result.PlayerGame)
                .ToList();
        }

        foreach (var playerGame in unmatchedAfterName)
        {
            enrichedGames.Add(new EnrichedPlayerGame
            {
                PlayerGame = playerGame,
                IGDBGame = null
            });
        }

        // Stage 5: Persist mappings and failures.
        if (useDatabase)
        {
            await databaseService.SaveGameMappings(
                mappingsToSave,
                cancellationToken);

            // Only record failures after both matching strategies have failed.
            await databaseService.SaveFailedLookups(
                unmatchedAfterName,
                cancellationToken);
        }

        // Final statistics.
        unmatchedGames = originalPlayerGameCount
            - databaseHits
            - matchedConceptGames
            - matchedByNameCount;

        _logger.LogInformation(
            "IGDB name fallback: matched {Matched}/{Total} games.",
            matchedByNameCount,
            nameLookups);

        _logger.LogInformation(
            "IGDB processing: {Unmatched}/{Total} games remained unmatched.",
            unmatchedGames,
            originalPlayerGameCount);

        foreach (var enrichedGame in enrichedGames)
        {
            // If this PlayerGame has exactly one trophy set, its current name
            // is based on the trophy set name. Prefer the IGDB game's name.
            if (enrichedGame.PlayerGame.TrophyData.Count == 1 &&
                enrichedGame.IGDBGame != null)
            {
                enrichedGame.PlayerGame.Name = enrichedGame.IGDBGame.Name;
            }

            if (enrichedGame.IGDBGame?.CoverId != null)
                enrichedGame.PlayerGame.ImageUrl = enrichedGame.IGDBGame.CoverId;
        }

        cancellationToken.ThrowIfCancellationRequested();
        stopwatch.Stop();

        var benchmarkResult = new IGDBBenchmarkResult
        {
            ProfileGames = originalPlayerGameCount,
            DatabaseHits = databaseHits,
            NameLookups = nameLookups,
            ConceptIdLookups = conceptLookups,
            UnmatchedGames = unmatchedGames,
            ProcessingTime = stopwatch.Elapsed
        };

        return new IGDBMatchResult(enrichedGames, benchmarkResult);
    }

    public async Task<IGDBBenchmarkResult> GetIGDBGamesBenchmark(
        List<PlayerGame> playerGames,
        CancellationToken cancellationToken = default)
    {
        var result = await GetIGDBGamesInternal(
            playerGames,
            cancellationToken: cancellationToken);
        return result.BenchmarkResult;
    }

    private async Task<IGDBLookupResult?> LookupByName(
        string Name,
        string Platform,
        CancellationToken cancellationToken)
    {
        var searchName = Name.Replace("\\", "\\\\").Replace("\"", "\\\"");

        var platformIds = Platform
            ?.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .SelectMany(p => p.Trim() switch
            {
                "PS4" => [48L, 165L],   // PlayStation 4 + PlayStation VR
                "PS5" => [167L, 390L],  // PlayStation 5 + PlayStation VR2
                "PS3" => [9L],
                "PSVITA" => [46L],
                _ => Array.Empty<long>()
            })
            .Distinct()
            .ToList() ?? [];

        // Filter to only main game, bundle, standalone expansion, episode, remake, remaster, expanded game and port
        var matches = await ExecuteIGDBRequest(() =>
            igdb.QueryAsync<Game>(
            IGDBClient.Endpoints.Games,
            $"""
            search "{searchName}";
            fields {gameQueryFields}, platforms.name;
            where game_type = (0,3,4,6,8,9,10,11);
            limit 100;
            """
            ),
            cancellationToken);

        var candidates = matches
        .Where(g =>
        {
            var platforms = g.Platforms?.Values;

            // No platform information: allow
            if (platforms == null || platforms.Length == 0) return true;

            // Platform information exists: require a match
            return platforms.Any(p => p.Id.HasValue && platformIds.Contains(p.Id.Value));
        })
        .Select(g =>
        {
            var candidateNames = new List<string> { g.Name };

            if (g.AlternativeNames?.Values != null)
            {
                candidateNames.AddRange(
                    g.AlternativeNames.Values
                        .Where(a => a.Name != null)
                        .Select(a => a.Name!)
                );
            }

            if (g.GameLocalizations?.Values != null)
            {
                candidateNames.AddRange(
                    g.GameLocalizations.Values
                        .Where(l => l.Name != null)
                        .Select(l => l.Name!)
                );
            }

            var similarity = candidateNames.Max(candidate =>
            {
                return StringSimilarity.JaroWinkler(NormaliseName(Name), NormaliseName(candidate));
            });

            return new
            {
                Game = g,
                Similarity = similarity
            };
        })
        .ToList();

        // When similarity is tied, prefer the shorter original IGDB name. Prevents an edition being prefered over main game
        var bestMatch = candidates
            .OrderByDescending(x => x.Similarity)
            .ThenBy(x => x.Game.Name?.Length ?? int.MaxValue)
            .FirstOrDefault();

        if (bestMatch != null)
        {
            if (bestMatch.Similarity >= 0.98)
            {
                // if (bestMatch.Similarity < 1.00) Console.WriteLine($"Fuzzy matched '{Name}' -> '{bestMatch.Game.Name}' ({bestMatch.Similarity:P1})");

                if (bestMatch.Game.Id != null)
                {
                    return new IGDBLookupResult(bestMatch.Game, CastToIGDBGame(bestMatch.Game));
                }
            }
            else
            {
                _logger.LogDebug(
                    "IGDB match confidence too low for '{GameName}': best candidate was '{Candidate}' ({Similarity:P1}).",
                    Name,
                    bestMatch.Game.Name,
                    bestMatch.Similarity);

                return null;
            }
        }

        _logger.LogDebug(
            "Could not find an IGDB entry for '{GameName}'.",
            Name);
        return null;
    }

    private async Task<IGDBLookupResult?> LookupByConceptId(
        int ConceptId,
        string Platform,
        CancellationToken cancellationToken)
    {
        var externalGames = await ExecuteIGDBRequest(() =>
            igdb.QueryAsync<ExternalGame>(
                IGDBClient.Endpoints.ExternalGames,
                $"""
                fields game, platform.name;
                where external_game_source = 36
                & uid = "{ConceptId}";
                limit 100;
                """
            ),
            cancellationToken);

        if (externalGames.Length == 0)
        {
            _logger.LogDebug(
                "Could not find an IGDB external game for Concept ID {ConceptId}.",
                ConceptId);
            return null;
        }

        var gameIds = externalGames
            .Where(e => e.Game?.Id != null)
            .Select(e => e.Game.Id)
            .Distinct()
            .ToList();

        var games = await ExecuteIGDBRequest(() =>
            igdb.QueryAsync<Game>(
                IGDBClient.Endpoints.Games,
                $"""
                fields {gameQueryFields};
                where id = ({string.Join(",", gameIds)})
                & game_type = (0,3,4,6,8,9,10,11);
                limit 100;
                """
            ),
            cancellationToken);

        var platformIds = Platform
            ?.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .SelectMany(p => p.Trim() switch
            {
                "PS4" => [48L, 165L],   // PlayStation 4 + PlayStation VR
                "PS5" => [167L, 390L],  // PlayStation 5 + PlayStation VR2
                "PS3" => [9L],
                "PSVITA" => [46L],
                _ => Array.Empty<long>()
            })
            .Distinct()
            .ToList() ?? [];

        var game = games.FirstOrDefault(g =>
        {
            var platforms = g.Platforms?.Values;
            if (platforms == null || platforms.Length == 0) return true;
            return platforms.Any(p => p.Id.HasValue && platformIds.Contains(p.Id.Value));
        });

        if (game != null)
        {
            // If this is an episode with a parent game, use its parent game instead.
            if (game.GameType?.Value?.Type == "Episode" && game.ParentGame?.Id != null)
            {
                var parentGame = (await ExecuteIGDBRequest(
                    () => igdb.QueryAsync<Game>(
                        IGDBClient.Endpoints.Games,
                        $"""
                        fields {gameQueryFields};
                        where id = {game.ParentGame.Id};
                        limit 1;
                        """),
                    cancellationToken)).FirstOrDefault();

                if (parentGame != null)
                {
                    _logger.LogDebug(
                        "Found parent game '{ParentGame}' for episode '{Episode}'.",
                        parentGame.Name,
                        game.Name);
                    game = parentGame;
                }
            }

            if (game.Id != null)
            {
                return new IGDBLookupResult(game, CastToIGDBGame(game));
            }
        }

        return null;
    }

    private static IGDBGame CastToIGDBGame(Game game)
    {
        if (game.Id == null) throw new InvalidOperationException("Cannot cast IGDB game without an ID");

        return new IGDBGame
        {
            IGDBId = game.Id.Value,
            Name = game.Name ?? "",
            CoverId = game.Cover?.Value?.ImageId,

            Franchises = game.Franchises?.Values?
                .Select(x => x.Name)
                .Where(x => x != null)
                .ToList() ?? [],

            GameModes = game.GameModes?.Values?
                .Select(x => x.Name)
                .Where(x => x != null)
                .ToList() ?? [],

            Genres = game.Genres?.Values?
                .Select(x => x.Name)
                .Where(x => x != null)
                .ToList() ?? [],

            Themes = game.Themes?.Values?
                .Select(x => x.Name)
                .Where(x => x != null)
                .ToList() ?? [],

            Developers = game.InvolvedCompanies?.Values?
                .Where(company => company.Developer == true)
                .Select(company => company.Company?.Value?.Name)
                .Where(name => name != null)
                .Select(name => name!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList() ?? [],

            Publishers = game.InvolvedCompanies?.Values?
                .Where(company => company.Publisher == true)
                .Select(company => company.Company?.Value?.Name)
                .Where(name => name != null)
                .Select(name => name!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList() ?? [],

            ReleaseDates = game.ReleaseDates?.Values?
            .Where(release => release.Platform?.Value?.Name?.Contains("PlayStation") == true)
            .Select(release => new Models.DTOs.ReleaseDate
            {
                Date = release.Date.HasValue
                    ? DateOnly.FromDateTime(release.Date.Value.Date)
                    : null,

                Platform = release.Platform?.Value?.Name switch
                {
                    "PlayStation 3" => "PS3",
                    "PlayStation Vita" => "PSVITA",
                    "PlayStation 4" => "PS4",
                    "PlayStation VR" => "PS4",
                    "PlayStation VR2" => "PS5",
                    "PlayStation 5" => "PS5",
                    _ => release.Platform?.Value?.Name
                },

                Region = release.ReleaseRegion?.Value?.Region
            })
            .ToList() ?? [],

            ESRB_Rating = game.AgeRatings?.Values?
                .FirstOrDefault(rating => rating.RatingCategory?.Value?.Organization?.Value?.Name == "ESRB")
                ?.RatingCategory?.Value?.Rating,

            PEGI_Rating = int.TryParse(
                    game.AgeRatings?.Values?
                        .FirstOrDefault(rating => rating.RatingCategory?.Value?.Organization?.Value?.Name == "PEGI")
                        ?.RatingCategory?.Value?.Rating,
                    out var pegiRating)
                ? pegiRating
                : null,

            ReviewRating = game.TotalRating,
            ReviewCount = game.TotalRatingCount
        };
    }

    private static string NormaliseName(string name)
    {
        var normalised = name.ToLowerInvariant();

        // Japanese punctuation variants
        normalised = normalised
            .Replace("～", "-")
            .Replace("　", " ")
            .Replace("！", "!")
            .Replace("？", "?");

        // Equivalent conjunctions
        // "Ratchet & Clank" == "Ratchet and Clank"
        normalised = normalised
            .Replace("&", " and ")
            .Replace("+", " and ");

        // Remove apostrophes
        // "Collector's" == "Collectors"
        // "Assassin's" == "Assassins"
        normalised = normalised
            .Replace("'", "")
            .Replace("’", "");

        // Normalise separators
        normalised = normalised
            .Replace(":", " ")
            .Replace("-", " ")
            .Replace("–", " ")
            .Replace("—", " ");

        // Collapse whitespace before suffix checking
        normalised = string.Join(
            " ",
            normalised.Split(
                ' ',
                StringSplitOptions.RemoveEmptyEntries
            )
        );

        // Remove ": the game"
        if (normalised.EndsWith(" the game")) normalised = normalised[..^9].Trim();

        // Remove simple suffixes
        string[] suffixes =
        [
            " hd",
            " dx",
            " ps vita"
        ];

        foreach (var suffix in suffixes)
        {
            if (normalised.EndsWith(suffix))
            {
                normalised = normalised[..^suffix.Length].Trim();
                break;
            }
        }

        // Remove edition variants
        string[] editions =
        [
            " deluxe edition",
            " gold edition",
            " complete edition",
            " definitive edition",
            " digital ultimate edition",
            " ultimate evil edition",
            " game of the year edition",
            " goty edition",
            " collectors edition",
            " legendary edition",
            " premium edition",
            " special edition",
            " enhanced edition",
            " ultimate edition",
            " console edition",
            " arena edition",
            " dawn edition",
            " rustless edition",
            " intruders edition",
            " extended edition",
        ];

        foreach (var edition in editions)
        {
            if (normalised.EndsWith(edition))
            {
                normalised = normalised[..^edition.Length].Trim();
                break;
            }
        }

        // Collapse whitespace again
        normalised = string.Join(
            " ",
            normalised.Split(
                ' ',
                StringSplitOptions.RemoveEmptyEntries
            )
        );

        return normalised.Trim();
    }

    private async Task<T> ExecuteIGDBRequest<T>(
        Func<Task<T>> request,
        CancellationToken cancellationToken)
    {
        try
        {
            return await requestGate.ExecuteAsync(request, cancellationToken);
        }
        catch (RestEase.ApiException exception)
        {
            _logger.LogError(
                exception,
                "IGDB request failed with status code {StatusCode}.",
                exception.StatusCode);
            throw;
        }
    }

    private static IGDBGame ConvertToIGDBGame(Models.Entities.Game game)
    {
        return new IGDBGame
        {
            IGDBId = game.IGDBId,
            Name = game.Name,
            CoverId = game.CoverId,
            Franchises = [.. game.Franchises.Select(f => f.Name)],
            GameModes = [.. game.GameModes.Select(gm => gm.Name)],
            Genres = [.. game.Genres.Select(g => g.Name)],
            Themes = [.. game.Themes.Select(t => t.Name)],

            Developers = [.. game.InvolvedCompanies
                .Where(ic => ic.Developer)
                .Select(ic => ic.Company?.Name)
                .Where(name => name != null)
                .Select(name => name!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList()],

            Publishers = [.. game.InvolvedCompanies
                .Where(ic => ic.Publisher)
                .Select(ic => ic.Company?.Name)
                .Where(name => name != null)
                .Select(name => name!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList()],

            ReleaseDates = [.. game.ReleaseDates.Select(rd => new Models.DTOs.ReleaseDate
            {
                Platform = rd.Platform,
                Date = rd.Date,
                Region = rd.Region?.Name
            })],

            ESRB_Rating = game.ESRB_Rating,
            PEGI_Rating = game.PEGI_Rating,
            ReviewRating = game.ReviewRating,
            ReviewCount = game.ReviewCount
        };
    }
}