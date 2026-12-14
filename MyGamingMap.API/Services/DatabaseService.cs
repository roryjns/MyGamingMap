using Microsoft.EntityFrameworkCore;
using MyGamingMap.API.Models.Entities;
using MyGamingMap.API.Models.DTOs;
using MyGamingMap.API.Data;

namespace MyGamingMap.API.Services;

public class DatabaseService(MyGamingMapContext context)
{
    private readonly MyGamingMapContext context = context;

    private static readonly Dictionary<string, string> PlayStationPlatforms = new()
    {
        { "PlayStation 3", "PS3" },
        { "PlayStation Vita", "PSVITA" },
        { "PlayStation 4", "PS4" },
        { "PlayStation VR", "PS4" },
        { "PlayStation 5", "PS5" },
        { "PlayStation VR2", "PS5" }
    };

    public async Task<HashSet<string>> GetAndIncrementFailedLookupKeys(
    IEnumerable<PlayerGame> playerGames,
    CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var retryThreshold = DateTimeOffset.UtcNow.AddDays(-30);

        // Remove entries that are old enough to be retried.
        await context.FailedLookups
            .Where(f => f.DateAdded < retryThreshold)
            .ExecuteDeleteAsync(cancellationToken);

        var candidates = playerGames
            .Select(g => new { g.Name, g.Platform })
            .Distinct()
            .ToArray();

        if (candidates.Length == 0)
            return [];

        var candidateKeys = candidates
            .Select(g => $"{g.Name}|{g.Platform}")
            .ToHashSet();

        var names = candidates.Select(g => g.Name).Distinct().ToArray();
        var platforms = candidates.Select(g => g.Platform).Distinct().ToArray();

        // Find existing failed lookups matching the candidate games.
        var existingFailures = await context.FailedLookups
            .AsNoTracking()
            .Where(f =>
                names.Contains(f.Name) &&
                platforms.Contains(f.Platform))
            .Select(f => new
            {
                f.Id,
                f.Name,
                f.Platform
            })
            .ToListAsync(cancellationToken);

        // Keep only exact name/platform matches.
        var matchingFailures = existingFailures
            .Where(f => candidateKeys.Contains($"{f.Name}|{f.Platform}"))
            .ToList();

        if (matchingFailures.Count == 0)
            return [];

        // Increment each matching failed lookup's attempt count atomically.
        var matchingIds = matchingFailures
            .Select(f => f.Id)
            .ToArray();

        await context.FailedLookups
            .Where(f => matchingIds.Contains(f.Id))
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(
                    f => f.AttemptCount,
                    f => f.AttemptCount + 1),
                cancellationToken);

        return [.. matchingFailures.Select(f => $"{f.Name}|{f.Platform}")];
    }
    public async Task<Dictionary<long, Game>> GetGamesByIGDBIds(
        IEnumerable<long> igdbIds,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var ids = igdbIds.Distinct().ToList();

        if (ids.Count == 0) return [];

        return await context.Games
            .AsNoTracking()
            .AsSplitQuery()
            .Where(g => ids.Contains(g.IGDBId))
            .Include(g => g.Franchises)
            .Include(g => g.GameModes)
            .Include(g => g.Genres)
            .Include(g => g.Themes)
            .Include(g => g.InvolvedCompanies)
                .ThenInclude(ic => ic.Company)
            .Include(g => g.ReleaseDates)
                .ThenInclude(rd => rd.Region)
            .ToDictionaryAsync(g => g.IGDBId, cancellationToken);
    }

    public async Task<Dictionary<PlayerGame, long>> GetIGDBIds(
        IEnumerable<PlayerGame> playerGames,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var games = playerGames.ToList();
        if (games.Count == 0) return [];

        var communicationIdsByGame = new Dictionary<PlayerGame, List<string>>();
        var allCommunicationIds = new HashSet<string>(StringComparer.Ordinal);
        var conceptIds = new HashSet<int>();

        foreach (var playerGame in games)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var communicationIds = playerGame.TrophyData
                .Where(t => t.NpCommunicationId != null)
                .Select(t => t.NpCommunicationId!)
                .Distinct(StringComparer.Ordinal)
                .ToList();

            communicationIdsByGame[playerGame] = communicationIds;
            allCommunicationIds.UnionWith(communicationIds);

            if (playerGame.ConceptId.HasValue)
                conceptIds.Add(playerGame.ConceptId.Value);
        }

        if (allCommunicationIds.Count == 0 && conceptIds.Count == 0)
            return [];

        // Resolve all profile mappings with one query rather than issuing up to
        // two database queries for every PSN game.
        IQueryable<GameMapping> mappingQuery = context.GameMappings.AsNoTracking();

        if (allCommunicationIds.Count > 0 && conceptIds.Count > 0)
        {
            mappingQuery = mappingQuery.Where(m =>
                (m.NpCommunicationId != null && allCommunicationIds.Contains(m.NpCommunicationId)) ||
                (m.ConceptId.HasValue && conceptIds.Contains(m.ConceptId.Value)));
        }
        else if (allCommunicationIds.Count > 0)
        {
            mappingQuery = mappingQuery.Where(m =>
                m.NpCommunicationId != null && allCommunicationIds.Contains(m.NpCommunicationId));
        }
        else
        {
            mappingQuery = mappingQuery.Where(m =>
                m.ConceptId.HasValue && conceptIds.Contains(m.ConceptId.Value));
        }

        var mappings = await mappingQuery
            .OrderBy(m => m.Id)
            .Select(m => new
            {
                m.Id,
                m.IGDBId,
                m.ConceptId,
                m.NpCommunicationId
            })
            .ToListAsync(cancellationToken);

        var mappingsByCommunicationId = new Dictionary<string, (long MappingId, long IGDBId)>(StringComparer.Ordinal);
        var mappingsByConceptId = new Dictionary<int, long>();

        foreach (var mapping in mappings)
        {
            if (mapping.NpCommunicationId != null)
                mappingsByCommunicationId.TryAdd(
                    mapping.NpCommunicationId,
                    (mapping.Id, mapping.IGDBId));

            if (mapping.ConceptId.HasValue)
                mappingsByConceptId.TryAdd(mapping.ConceptId.Value, mapping.IGDBId);
        }

        var result = new Dictionary<PlayerGame, long>();

        foreach (var playerGame in games)
        {
            // Prefer the earliest matching NP Communication ID mapping,
            // matching the original preference for the more specific key.
            (long MappingId, long IGDBId)? communicationMatch = null;

            foreach (var communicationId in communicationIdsByGame[playerGame])
            {
                if (mappingsByCommunicationId.TryGetValue(communicationId, out var candidate) &&
                    (communicationMatch == null || candidate.MappingId < communicationMatch.Value.MappingId))
                {
                    communicationMatch = candidate;
                }
            }

            if (communicationMatch.HasValue)
            {
                result.TryAdd(playerGame, communicationMatch.Value.IGDBId);
                continue;
            }

            // Fall back to ConceptId only when no NP Communication ID matched.
            if (playerGame.ConceptId.HasValue &&
                mappingsByConceptId.TryGetValue(playerGame.ConceptId.Value, out var conceptMatch))
            {
                result.TryAdd(playerGame, conceptMatch);
            }
        }

        return result;
    }

    public async Task SaveGame(
        IGDB.Models.Game game,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (game.Id == null) return;

        var existingGame = await context.Games
            .Include(g => g.Collections)
            .Include(g => g.Franchises)
            .Include(g => g.GameEngines)
            .Include(g => g.GameModes)
            .Include(g => g.GameType)
            .Include(g => g.Genres)
            .Include(g => g.InvolvedCompanies)
            .Include(g => g.PlayerPerspectives)
            .Include(g => g.Screenshots)
            .Include(g => g.Themes)
            .Include(g => g.ReleaseDates)
            .AsSplitQuery()
            .FirstOrDefaultAsync(g => g.IGDBId == game.Id.Value, cancellationToken);

        // No update required
        var gameNeedsUpdate = existingGame == null || existingGame.UpdatedAt < game.UpdatedAt;

        var dbGame = existingGame ?? new Game
        {
            IGDBId = game.Id.Value
        };

        if (existingGame == null) context.Games.Add(dbGame);

        if (gameNeedsUpdate)
        {
            dbGame.Name = game.Name ?? "";
            dbGame.CoverId = game.Cover?.Value?.ImageId;

            dbGame.ESRB_Rating = game.AgeRatings?.Values?
                .FirstOrDefault(r =>
                    r.RatingCategory?.Value?.Organization?.Value?.Name == "ESRB")
                ?.RatingCategory?.Value?.Rating;

            dbGame.PEGI_Rating = int.TryParse(
                game.AgeRatings?.Values?
                    .FirstOrDefault(r =>
                        r.RatingCategory?.Value?.Organization?.Value?.Name == "PEGI")
                    ?.RatingCategory?.Value?.Rating,
                out var pegi)
                ? pegi
                : null;

            dbGame.ReviewRating = game.TotalRating;
            dbGame.ReviewCount = game.TotalRatingCount;
            dbGame.Storyline = game.Storyline;
            dbGame.Summary = game.Summary;
            dbGame.UpdatedAt = game.UpdatedAt ?? DateTimeOffset.MinValue;
            dbGame.ReleaseDates = await GetReleaseDates(game, cancellationToken);
            dbGame.Screenshots = await GetOrCreateIGDBEntities(
                game.Screenshots?.Values,
                s => s.Id,
                s => new Screenshot
                {
                    Id = s.Id!.Value,
                    ImageId = s.ImageId ?? ""
                },
                entity => entity.Id,
                context.Screenshots,
                cancellationToken
            );
        }

        // These always run so shared entities stay updated
        dbGame.Collections = await GetOrCreateIGDBEntities(
            game.Collections?.Values,
            c => c.Id,
            c => new Collection
            {
                Id = c.Id!.Value,
                Name = c.Name ?? "",
                UpdatedAt = c.UpdatedAt ?? DateTimeOffset.MinValue
            },
            entity => entity.Id,
            context.Collections,
            cancellationToken
        );

        dbGame.Franchises = await GetOrCreateIGDBEntities(
            game.Franchises?.Values,
            f => f.Id,
            f => new Franchise
            {
                Id = f.Id!.Value,
                Name = f.Name ?? "",
                UpdatedAt = f.UpdatedAt ?? DateTimeOffset.MinValue
            },
            entity => entity.Id,
            context.Franchises,
            cancellationToken
        );

        dbGame.GameEngines = await GetOrCreateIGDBEntities(
            game.GameEngines?.Values,
            e => e.Id,
            e => new GameEngine
            {
                Id = e.Id!.Value,
                Name = e.Name ?? "",
                LogoImageId = e.Logo?.Value?.ImageId,
                UpdatedAt = e.UpdatedAt ?? DateTimeOffset.MinValue
            },
            entity => entity.Id,
            context.GameEngines,
            cancellationToken
        );

        dbGame.GameModes = await GetOrCreateIGDBEntities(
            game.GameModes?.Values,
            m => m.Id,
            m => new GameMode
            {
                Id = m.Id!.Value,
                Name = m.Name ?? "",
                UpdatedAt = m.UpdatedAt ?? DateTimeOffset.MinValue
            },
            entity => entity.Id,
            context.GameModes,
            cancellationToken
        );

        dbGame.Genres = await GetOrCreateIGDBEntities(
            game.Genres?.Values,
            g => g.Id,
            g => new Genre
            {
                Id = g.Id!.Value,
                Name = g.Name ?? "",
                UpdatedAt = g.UpdatedAt ?? DateTimeOffset.MinValue
            },
            entity => entity.Id,
            context.Genres,
            cancellationToken
        );

        dbGame.PlayerPerspectives = await GetOrCreateIGDBEntities(
            game.PlayerPerspectives?.Values,
            p => p.Id,
            p => new PlayerPerspective
            {
                Id = p.Id!.Value,
                Name = p.Name ?? "",
                UpdatedAt = p.UpdatedAt ?? DateTimeOffset.MinValue
            },
            entity => entity.Id,
            context.PlayerPerspectives,
            cancellationToken
        );

        dbGame.Themes = await GetOrCreateIGDBEntities(
            game.Themes?.Values,
            t => t.Id,
            t => new Theme
            {
                Id = t.Id!.Value,
                Name = t.Name ?? "",
                UpdatedAt = t.UpdatedAt ?? DateTimeOffset.MinValue
            },
            entity => entity.Id,
            context.Themes,
            cancellationToken
        );

        if (game.GameType?.Value != null)
        {
            dbGame.GameType = await GetOrCreateIGDBEntity(
                game.GameType.Value.Id!.Value,
                game.GameType.Value.UpdatedAt,
                () => new GameType
                {
                    Id = game.GameType.Value.Id.Value,
                    Name = game.GameType.Value.Type ?? "",
                    UpdatedAt = game.GameType.Value.UpdatedAt ?? DateTimeOffset.MinValue
                },
                context.GameTypes,
                existing =>
                {
                    existing.Name = game.GameType.Value.Type ?? "";
                },
                cancellationToken
            );
        }

        await UpdateInvolvedCompanies(dbGame, game, cancellationToken);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            Console.WriteLine("CONCURRENCY EXCEPTION");

            foreach (var entry in ex.Entries)
            {
                Console.WriteLine($"Entity: {entry.Entity.GetType().Name}");
                Console.WriteLine($"State: {entry.State}");

                foreach (var property in entry.Properties)
                {
                    Console.WriteLine(
                        $"  {property.Metadata.Name}: " +
                        $"Current={property.CurrentValue}, " +
                        $"Original={property.OriginalValue}"
                    );
                }

                var databaseValues = await entry.GetDatabaseValuesAsync(cancellationToken);

                if (databaseValues == null)
                {
                    Console.WriteLine("  DATABASE ROW DOES NOT EXIST");
                }
                else
                {
                    Console.WriteLine("  DATABASE ROW EXISTS");

                    foreach (var property in databaseValues.Properties)
                    {
                        Console.WriteLine(
                            $"  DB {property.Name}: " +
                            $"{databaseValues[property]}"
                        );
                    }
                }
            }

            throw;
        }
    }

    public async Task SaveGameMappings(
        IEnumerable<(PlayerGame PlayerGame, long IGDBId)> mappingEntries,
        CancellationToken cancellationToken = default)
    {
        var desiredMappings = new Dictionary<GameMappingKey, long>();

        foreach (var (playerGame, igdbId) in mappingEntries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var npCommunicationIds = playerGame.TrophyData?
                .Where(t => t.NpCommunicationId != null)
                .Select(t => t.NpCommunicationId!)
                .Distinct(StringComparer.Ordinal)
                .ToList() ?? [];

            if (playerGame.ConceptId == null && npCommunicationIds.Count == 0)
                continue;

            if (npCommunicationIds.Count == 0)
            {
                desiredMappings.TryAdd(
                    new GameMappingKey(playerGame.ConceptId, null),
                    igdbId);
                continue;
            }

            foreach (var npCommunicationId in npCommunicationIds)
            {
                desiredMappings.TryAdd(
                    new GameMappingKey(playerGame.ConceptId, npCommunicationId),
                    igdbId);
            }
        }

        if (desiredMappings.Count == 0)
            return;

        var conceptIds = desiredMappings.Keys
            .Where(key => key.ConceptId.HasValue)
            .Select(key => key.ConceptId!.Value)
            .Distinct()
            .ToList();

        var communicationIds = desiredMappings.Keys
            .Where(key => key.NpCommunicationId != null)
            .Select(key => key.NpCommunicationId!)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        // Fetch all potentially existing composite keys in one query. The
        // in-memory HashSet then removes any rows that only share one part.
        var existingRows = await context.GameMappings
            .AsNoTracking()
            .Where(mapping =>
                (mapping.ConceptId.HasValue && conceptIds.Contains(mapping.ConceptId.Value)) ||
                (mapping.NpCommunicationId != null && communicationIds.Contains(mapping.NpCommunicationId)))
            .Select(mapping => new
            {
                mapping.ConceptId,
                mapping.NpCommunicationId
            })
            .ToListAsync(cancellationToken);

        var existingMappings = existingRows
            .Select(mapping => new GameMappingKey(
                mapping.ConceptId,
                mapping.NpCommunicationId))
            .ToHashSet();
        var added = false;

        foreach (var (key, igdbId) in desiredMappings)
        {
            if (!existingMappings.Add(key))
                continue;

            context.GameMappings.Add(new GameMapping
            {
                IGDBId = igdbId,
                ConceptId = key.ConceptId,
                NpCommunicationId = key.NpCommunicationId
            });

            added = true;
        }

        if (added)
            await context.SaveChangesAsync(cancellationToken);
    }

    public async Task SaveFailedLookups(
        IEnumerable<PlayerGame> playerGames,
        CancellationToken cancellationToken = default)
    {
        var attemptCounts = new Dictionary<FailedLookupKey, int>();

        foreach (var playerGame in playerGames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var key = new FailedLookupKey(playerGame.Name, playerGame.Platform);
            attemptCounts.TryGetValue(key, out var count);
            attemptCounts[key] = count + 1;
        }

        if (attemptCounts.Count == 0)
            return;

        var names = attemptCounts.Keys.Select(key => key.Name).Distinct().ToList();
        var platforms = attemptCounts.Keys.Select(key => key.Platform).Distinct().ToList();

        // The two IN filters deliberately fetch a small superset; exact
        // (name, platform) matching is performed using the composite key.
        var existingLookups = await context.FailedLookups
            .Where(lookup => names.Contains(lookup.Name) && platforms.Contains(lookup.Platform))
            .ToListAsync(cancellationToken);

        var existingByKey = existingLookups.ToDictionary(
            lookup => new FailedLookupKey(lookup.Name, lookup.Platform));
        var now = DateTimeOffset.UtcNow;

        foreach (var (key, attempts) in attemptCounts)
        {
            if (existingByKey.TryGetValue(key, out var existing))
            {
                existing.AttemptCount += attempts;
                existing.DateAdded = now;
                continue;
            }

            context.FailedLookups.Add(new FailedLookup
            {
                Name = key.Name,
                Platform = key.Platform,
                AttemptCount = attempts,
                DateAdded = now
            });
        }

        await context.SaveChangesAsync(cancellationToken);
    }

    private readonly record struct GameMappingKey(
        int? ConceptId,
        string? NpCommunicationId);

    private readonly record struct FailedLookupKey(
        string Name,
        string Platform);

    private static async Task<List<TEntity>> GetOrCreateIGDBEntities<TSource, TEntity>(
        IEnumerable<TSource>? sourceItems,
        Func<TSource, long?> sourceIdSelector,
        Func<TSource, TEntity> factory,
        Func<TEntity, long> entityIdSelector,
        DbSet<TEntity> dbSet,
        CancellationToken cancellationToken)
        where TEntity : class
    {
        // Keep the first source item for each ID, matching the previous
        // First(...) behaviour while avoiding repeated scans of IGDB arrays.
        var sourceById = new Dictionary<long, TSource>();

        foreach (var sourceItem in sourceItems ?? Enumerable.Empty<TSource>())
        {
            if (sourceIdSelector(sourceItem) is long id)
                sourceById.TryAdd(id, sourceItem);
        }

        if (sourceById.Count == 0)
            return [];

        var existingById = dbSet.Local
            .Where(entity => sourceById.ContainsKey(entityIdSelector(entity)))
            .ToDictionary(entityIdSelector);

        // FindAsync previously reused tracked entities without querying the
        // database. Preserve that behaviour, and fetch only the IDs that are
        // not already present in the change tracker.
        var missingIds = sourceById.Keys
            .Where(id => !existingById.ContainsKey(id))
            .ToList();

        if (missingIds.Count > 0)
        {
            var databaseEntities = await dbSet
                .Where(entity => missingIds.Contains(EF.Property<long>(entity, "Id")))
                .ToListAsync(cancellationToken);

            foreach (var entity in databaseEntities)
                existingById.TryAdd(entityIdSelector(entity), entity);
        }

        var entities = new List<TEntity>(sourceById.Count);

        foreach (var (id, sourceItem) in sourceById)
        {
            if (existingById.TryGetValue(id, out var existing))
            {
                entities.Add(existing);
                continue;
            }

            var entity = factory(sourceItem);
            dbSet.Add(entity);
            entities.Add(entity);
        }

        return entities;
    }

    private static async Task<T> GetOrCreateIGDBEntity<T>(
        long id,
        DateTimeOffset? updatedAt,
        Func<T> factory,
        DbSet<T> dbSet,
        Action<T>? update,
        CancellationToken cancellationToken)
        where T : class
    {
        var existing = await dbSet.FindAsync(new object?[] { id }, cancellationToken);

        if (existing != null)
        {
            if (updatedAt.HasValue)
            {
                var entityUpdatedAt = (DateTimeOffset?)typeof(T).GetProperty("UpdatedAt")?.GetValue(existing);

                if (entityUpdatedAt == null || entityUpdatedAt < updatedAt.Value)
                {
                    update?.Invoke(existing);
                    typeof(T).GetProperty("UpdatedAt")?.SetValue(existing, updatedAt.Value);
                }
            }

            return existing;
        }

        var entity = factory();
        typeof(T).GetProperty("UpdatedAt")?.SetValue(entity, updatedAt ?? DateTimeOffset.MinValue);
        dbSet.Add(entity);

        return entity;
    }

    private async Task UpdateInvolvedCompanies(
        Game dbGame,
        IGDB.Models.Game game,
        CancellationToken cancellationToken)
    {
        var igdbCompanies = game.InvolvedCompanies?.Values;

        if (igdbCompanies == null)
        {
            dbGame.InvolvedCompanies.Clear();
            return;
        }

        var relevantCompanies = igdbCompanies
            .Where(company =>
                (company.Developer ?? false) ||
                (company.Publisher ?? false))
            .Where(company =>
                company.Id != null &&
                company.Company?.Value?.Id != null)
            .ToList();

        var companyEntities = await GetOrCreateUpdatedIGDBEntities(
            relevantCompanies.Select(company => company.Company!.Value),
            company => company.Id,
            company => company.UpdatedAt,
            company => new Company
            {
                Id = company.Id!.Value,
                Name = company.Name ?? "",
                LogoImageId = company.Logo?.Value?.ImageId,
                UpdatedAt = company.UpdatedAt ?? DateTimeOffset.MinValue
            },
            entity => entity.Id,
            entity => entity.UpdatedAt,
            (entity, source) =>
            {
                entity.Name = source.Name ?? "";
                entity.LogoImageId = source.Logo?.Value?.ImageId;
                entity.UpdatedAt = source.UpdatedAt!.Value;
            },
            context.Companies,
            cancellationToken);

        var relevantIds = relevantCompanies
            .Select(company => company.Id!.Value)
            .ToHashSet();

        var relationshipsById = dbGame.InvolvedCompanies
            .ToDictionary(relationship => relationship.Id);

        // Remove relationships no longer present in the IGDB response.
        foreach (var relationship in relationshipsById.Values.ToList())
        {
            if (relevantIds.Contains(relationship.Id))
                continue;

            dbGame.InvolvedCompanies.Remove(relationship);
            relationshipsById.Remove(relationship.Id);
        }

        foreach (var involvedCompany in relevantCompanies)
        {
            var involvedCompanyId = involvedCompany.Id!.Value;
            var companyId = involvedCompany.Company!.Value.Id!.Value;
            var company = companyEntities[companyId];
            var developer = involvedCompany.Developer ?? false;
            var publisher = involvedCompany.Publisher ?? false;

            if (relationshipsById.TryGetValue(involvedCompanyId, out var existing))
            {
                existing.Company = company;
                existing.Developer = developer;
                existing.Publisher = publisher;
                continue;
            }

            var relationship = new InvolvedCompany
            {
                Id = involvedCompanyId,
                Game = dbGame,
                Company = company,
                Developer = developer,
                Publisher = publisher
            };

            context.InvolvedCompanies.Add(relationship);
            relationshipsById.Add(involvedCompanyId, relationship);
        }
    }

    private async Task<List<Models.Entities.ReleaseDate>> GetReleaseDates(
        IGDB.Models.Game game,
        CancellationToken cancellationToken)
    {
        if (game.ReleaseDates?.Values == null)
            return [];

        var supportedReleaseDates = game.ReleaseDates.Values
            .Select(releaseDate =>
            {
                var platformName = releaseDate.Platform?.Value?.Name;
                return new
                {
                    ReleaseDate = releaseDate,
                    Platform = platformName != null &&
                        PlayStationPlatforms.TryGetValue(platformName, out var platform)
                            ? platform
                            : null
                };
            })
            .Where(item => item.Platform != null)
            .ToList();

        var regions = await GetOrCreateUpdatedIGDBEntities(
            supportedReleaseDates
                .Select(item => item.ReleaseDate.ReleaseRegion?.Value)
                .Where(region => region?.Id != null)
                .Select(region => region!),
            region => region.Id,
            region => region.UpdatedAt,
            region => new Region
            {
                Id = region.Id!.Value,
                Name = region.Region ?? "",
                UpdatedAt = region.UpdatedAt ?? DateTimeOffset.MinValue
            },
            entity => entity.Id,
            entity => entity.UpdatedAt,
            (entity, source) =>
            {
                entity.Name = source.Region ?? "";
                entity.UpdatedAt = source.UpdatedAt!.Value;
            },
            context.Regions,
            cancellationToken);

        return supportedReleaseDates
            .Select(item =>
            {
                var igdbRegionId = item.ReleaseDate.ReleaseRegion?.Value?.Id;
                var region = igdbRegionId.HasValue && regions.TryGetValue(igdbRegionId.Value, out var foundRegion)
                    ? foundRegion
                    : null;

                return new Models.Entities.ReleaseDate
                {
                    Platform = item.Platform,
                    Region = region,
                    Date = item.ReleaseDate.Date.HasValue
                        ? DateOnly.FromDateTime(item.ReleaseDate.Date.Value.Date)
                        : null
                };
            })
            .ToList();
    }

    private static async Task<Dictionary<long, TEntity>> GetOrCreateUpdatedIGDBEntities<TSource, TEntity>(
        IEnumerable<TSource> sourceItems,
        Func<TSource, long?> sourceIdSelector,
        Func<TSource, DateTimeOffset?> sourceUpdatedAtSelector,
        Func<TSource, TEntity> factory,
        Func<TEntity, long> entityIdSelector,
        Func<TEntity, DateTimeOffset> entityUpdatedAtSelector,
        Action<TEntity, TSource> update,
        DbSet<TEntity> dbSet,
        CancellationToken cancellationToken)
        where TEntity : class
    {
        // Keep the latest source representation for each ID, just as the old
        // sequential FindAsync path would leave the entity at its newest version.
        var sourceById = new Dictionary<long, TSource>();

        foreach (var source in sourceItems)
        {
            if (sourceIdSelector(source) is not long id)
                continue;

            if (!sourceById.TryGetValue(id, out var previous))
            {
                sourceById.Add(id, source);
                continue;
            }

            var previousUpdatedAt = sourceUpdatedAtSelector(previous);
            var currentUpdatedAt = sourceUpdatedAtSelector(source);

            if (currentUpdatedAt.HasValue &&
                (!previousUpdatedAt.HasValue || currentUpdatedAt.Value > previousUpdatedAt.Value))
            {
                sourceById[id] = source;
            }
        }

        if (sourceById.Count == 0)
            return [];

        var entitiesById = dbSet.Local
            .Where(entity => sourceById.ContainsKey(entityIdSelector(entity)))
            .ToDictionary(entityIdSelector);

        var missingIds = sourceById.Keys
            .Where(id => !entitiesById.ContainsKey(id))
            .ToList();

        if (missingIds.Count > 0)
        {
            var databaseEntities = await dbSet
                .Where(entity => missingIds.Contains(EF.Property<long>(entity, "Id")))
                .ToListAsync(cancellationToken);

            foreach (var entity in databaseEntities)
                entitiesById.TryAdd(entityIdSelector(entity), entity);
        }

        foreach (var (id, source) in sourceById)
        {
            if (entitiesById.TryGetValue(id, out var existing))
            {
                var sourceUpdatedAt = sourceUpdatedAtSelector(source);

                if (sourceUpdatedAt.HasValue &&
                    entityUpdatedAtSelector(existing) < sourceUpdatedAt.Value)
                {
                    update(existing, source);
                }

                continue;
            }

            var entity = factory(source);
            dbSet.Add(entity);
            entitiesById.Add(id, entity);
        }

        return entitiesById;
    }


}