using System.Net.Http.Headers;
using System.Text.Json;

internal enum SpeedrunComTiming
{
    Realtime,
    RealtimeNoLoads,
    InGame
}

internal static class SpeedrunComTimingPolicy
{
    internal static string? DifferenceReason(SpeedrunComTiming timing, bool precisionMode,
        bool includeLoads, bool pauseInBook, bool pauseOnFocusLoss)
    {
        if (!precisionMode) return "Gizmo is using a frame-count timer.";
        if (pauseInBook) return "Gizmo pauses in the book menu.";
        if (pauseOnFocusLoss) return "Gizmo pauses when Pitfall loses focus.";
        return timing switch
        {
            SpeedrunComTiming.Realtime when !includeLoads => "Speedrun.com timing includes loads; Gizmo excludes them.",
            SpeedrunComTiming.RealtimeNoLoads when includeLoads => "Speedrun.com timing is loadless; Gizmo includes loads.",
            SpeedrunComTiming.InGame => "In-game leaderboard time is not the same clock as Gizmo's elapsed timer.",
            _ => "Start, finish, load and focus timing have not been verified in-game."
        };
    }
}

internal sealed record SpeedrunComCategory(string Id, string Name, string Type, string Weblink, bool Miscellaneous)
{
    public override string ToString() => $"{Name} · {(Type == "per-level" ? "individual level" : "full game")}";
}

internal sealed record SpeedrunComLevel(string Id, string Name);
internal sealed record SpeedrunComPlatform(string Id, string Name);

internal sealed record SpeedrunComGameCatalog(
    string GameId,
    string GameName,
    string Weblink,
    IReadOnlyList<SpeedrunComCategory> Categories,
    IReadOnlyList<SpeedrunComLevel> Levels,
    IReadOnlyList<SpeedrunComPlatform> Platforms);

internal sealed record SpeedrunComRun(
    int Place,
    string Player,
    long ElapsedTicks,
    string Platform,
    string? Date,
    string Weblink,
    string? RunId = null);

internal sealed record SavedOnlineRun(string RunId, string Player, long ElapsedTicks,
    string Category, string Platform, SpeedrunComTiming Timing, DateTimeOffset FetchedAt,
    string? CategoryId = null, string? PlatformId = null, int Place = 0)
{
    internal SpeedrunComComparison? Refresh(SpeedrunComComparison incoming)
    {
        if (incoming.Category.Type != "per-game" || CategoryId != incoming.Category.Id ||
            Timing != incoming.Timing || PlatformId != incoming.PlatformId ||
            incoming.Boards.Count != 1) return null;
        var board = incoming.Boards[0];
        var match = board.Runs.FirstOrDefault(r => r.RunId == RunId);
        if (match is null || match.Place is < 1 or > 10) return null;
        // Rank-based display helpers must prefer the saved run even in a tie.
        return incoming with { RequestedRank = match.Place,
            Boards = [board with { Runs = board.Runs.OrderByDescending(r => r.RunId == RunId).ToArray() }] };
    }

    internal static SavedOnlineRun? From(SpeedrunComComparison comparison)
    {
        if (comparison.Category.Type != "per-game") return null;
        var run = comparison.Boards.FirstOrDefault()?.Runs.FirstOrDefault(r => r.Place == comparison.RequestedRank);
        if (run?.RunId is not { Length: > 0 and <= 64 } id || !id.All(char.IsAsciiLetterOrDigit)) return null;
        return new(id, run.Player, run.ElapsedTicks, comparison.Category.Name, run.Platform,
            comparison.Timing, comparison.FetchedAt, comparison.Category.Id, comparison.PlatformId, run.Place);
    }
}

internal sealed record SpeedrunComLeaderboard(
    string CategoryId,
    string CategoryName,
    string? LevelId,
    string? LevelName,
    string Weblink,
    IReadOnlyList<SpeedrunComRun> Runs);

internal sealed record SpeedrunComComparison(
    SpeedrunComCategory Category,
    SpeedrunComTiming Timing,
    string? PlatformId,
    string PlatformName,
    int RequestedRank,
    DateTimeOffset FetchedAt,
    IReadOnlyList<SpeedrunComLeaderboard> Boards,
    string? PartialWarning = null);

/// <summary>Read-only, bounded Speedrun.com API access. It never submits or edits runs.</summary>
internal sealed class SpeedrunComClient
{
    private const int MaximumJsonBytes = 2 * 1024 * 1024;
    private static readonly Uri ApiBase = new("https://www.speedrun.com/api/v1/");
    private static readonly HttpClient SharedClient = CreateHttpClient();
    private readonly HttpClient _http;

    internal SpeedrunComClient() : this(SharedClient) { }

    internal SpeedrunComClient(HttpClient http)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _http.BaseAddress ??= ApiBase;
    }

    internal async Task<SpeedrunComGameCatalog> LoadGameCatalogAsync(CancellationToken cancellationToken = default)
    {
        using JsonDocument document = await GetJsonAsync("games/ptle?embed=categories,levels,platforms", cancellationToken);
        JsonElement game = RequiredDataObject(document.RootElement, "game");
        string gameId = RequiredString(game, "id");
        string gameName = ReadInternationalName(game) ?? ReadString(game, "abbreviation") ?? "Pitfall: The Lost Expedition";
        string gameWeblink = ReadString(game, "weblink") ?? "https://www.speedrun.com/ptle";

        List<SpeedrunComCategory> categories = ReadEmbeddedArray(game, "categories")
            .Select(item => new SpeedrunComCategory(
                RequiredString(item, "id"),
                ReadString(item, "name") ?? "Unnamed category",
                ReadString(item, "type") ?? "per-game",
                ReadString(item, "weblink") ?? gameWeblink,
                ReadBoolean(item, "miscellaneous")))
            .Where(item => item.Type is "per-game" or "per-level")
            .ToList();
        List<SpeedrunComLevel> levels = ReadEmbeddedArray(game, "levels")
            .Select(item => new SpeedrunComLevel(RequiredString(item, "id"), ReadString(item, "name") ?? "Unnamed level"))
            .ToList();
        List<SpeedrunComPlatform> platforms = ReadEmbeddedArray(game, "platforms")
            .Select(item => new SpeedrunComPlatform(RequiredString(item, "id"), ReadString(item, "name") ?? "Unnamed platform"))
            .ToList();

        if (categories.Count == 0)
            throw new InvalidDataException("Speedrun.com returned no usable Pitfall categories.");
        return new SpeedrunComGameCatalog(gameId, gameName, gameWeblink, categories, levels, platforms);
    }

    internal async Task<SpeedrunComComparison> LoadComparisonAsync(
        SpeedrunComGameCatalog catalog,
        SpeedrunComCategory category,
        SpeedrunComTiming timing,
        string? platformId,
        int requestedRank,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(category);
        if (requestedRank is < 1 or > 10) throw new ArgumentOutOfRangeException(nameof(requestedRank));
        if (!catalog.Categories.Any(item => string.Equals(item.Id, category.Id, StringComparison.Ordinal)))
            throw new InvalidDataException("The selected category is not part of the loaded Pitfall game data.");
        if (platformId is not null && !catalog.Platforms.Any(item => string.Equals(item.Id, platformId, StringComparison.Ordinal)))
            throw new InvalidDataException("The selected platform is not part of the loaded Pitfall game data.");

        string platformName = platformId is null ? "All platforms" :
            catalog.Platforms.First(item => item.Id == platformId).Name;
        var boards = new List<SpeedrunComLeaderboard>();
        string? partialWarning = null;

        if (category.Type == "per-game")
        {
            boards.Add(await LoadLeaderboardAsync(catalog.GameId, category, null, null, timing, platformId, 10,
                catalog, cancellationToken));
        }
        else
        {
            using JsonDocument records = await GetJsonAsync(
                $"categories/{Escape(category.Id)}/records?top=1&skip-empty=yes", cancellationToken);
            JsonElement rows = RequiredDataArray(records.RootElement, "level records");
            var levelsById = catalog.Levels.ToDictionary(item => item.Id, StringComparer.Ordinal);
            var validBoardLevels = new List<(string Id, string Name)>();
            foreach (JsonElement row in rows.EnumerateArray())
            {
                string? id = ReadResourceId(row, "level");
                if (id is null) continue;
                string name = levelsById.TryGetValue(id, out SpeedrunComLevel? level)
                    ? level.Name
                    : ReadResourceName(row, "level") ?? $"Unknown level ({id})";
                if (!validBoardLevels.Any(item => item.Id == id)) validBoardLevels.Add((id, name));
            }

            if (validBoardLevels.Count == 0)
                throw new InvalidDataException("Speedrun.com returned no level boards for this individual-level category.");

            using var concurrency = new SemaphoreSlim(2, 2);
            var tasks = validBoardLevels.Select(async level =>
            {
                await concurrency.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    return await LoadLeaderboardAsync(catalog.GameId, category, level.Id, level.Name, timing,
                        platformId, 10, catalog, cancellationToken).ConfigureAwait(false);
                }
                finally { concurrency.Release(); }
            }).ToArray();

            foreach (Task<SpeedrunComLeaderboard> task in tasks)
            {
                try { boards.Add(await task.ConfigureAwait(false)); }
                catch (HttpRequestException error)
                {
                    partialWarning ??= "Some individual-level boards could not be loaded: " + error.Message;
                }
            }
        }

        return new SpeedrunComComparison(category, timing, platformId, platformName, requestedRank,
            DateTimeOffset.UtcNow, boards, partialWarning);
    }

    private async Task<SpeedrunComLeaderboard> LoadLeaderboardAsync(
        string gameId,
        SpeedrunComCategory category,
        string? levelId,
        string? levelName,
        SpeedrunComTiming timing,
        string? platformId,
        int top,
        SpeedrunComGameCatalog catalog,
        CancellationToken cancellationToken)
    {
        string path = levelId is null
            ? $"leaderboards/{Escape(gameId)}/category/{Escape(category.Id)}"
            : $"leaderboards/{Escape(gameId)}/level/{Escape(levelId)}/{Escape(category.Id)}";
        var query = new List<string> { $"top={top}", $"timing={TimingValue(timing)}", "embed=players,platforms" };
        if (platformId is not null) query.Add("platform=" + Escape(platformId));

        using JsonDocument document = await GetJsonAsync(path + "?" + string.Join('&', query), cancellationToken);
        JsonElement leaderboard = RequiredDataObject(document.RootElement, "leaderboard");
        Dictionary<string, string> playerNames = ReadEmbeddedArray(leaderboard, "players")
            .Where(item => ReadString(item, "id") is not null)
            .ToDictionary(item => ReadString(item, "id")!, item => ReadInternationalName(item) ?? "Unknown runner",
                StringComparer.Ordinal);
        Dictionary<string, string> platformNames = catalog.Platforms.ToDictionary(item => item.Id, item => item.Name,
            StringComparer.Ordinal);
        foreach (JsonElement platform in ReadEmbeddedArray(leaderboard, "platforms"))
        {
            if (ReadString(platform, "id") is string id && ReadString(platform, "name") is string name)
                platformNames[id] = name;
        }

        var runs = new List<SpeedrunComRun>();
        if (leaderboard.TryGetProperty("runs", out JsonElement entries) && entries.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement entry in entries.EnumerateArray())
            {
                if (!entry.TryGetProperty("run", out JsonElement run) || run.ValueKind != JsonValueKind.Object) continue;
                int place = ReadInt(entry, "place");
                if (place < 1 || !TryReadRunTime(run, timing, out long ticks)) continue;
                string? platform = ReadNestedString(run, "system", "platform");
                string platformText = platform is not null && platformNames.TryGetValue(platform, out string? knownPlatform)
                    ? knownPlatform : platform is null ? "Unspecified platform" : platform;
                runs.Add(new SpeedrunComRun(place, ReadRunnerNames(run, playerNames), ticks, platformText,
                    ReadString(run, "date"), ReadString(run, "weblink") ?? category.Weblink, ReadString(run, "id")));
            }
        }
        runs.Sort((left, right) => left.Place.CompareTo(right.Place));
        string boardWeblink = ReadString(leaderboard, "weblink") ??
            (levelId is null ? category.Weblink : $"https://www.speedrun.com/ptle/level/{Uri.EscapeDataString(levelId)}");
        return new SpeedrunComLeaderboard(category.Id, category.Name, levelId, levelName, boardWeblink, runs);
    }

    private async Task<JsonDocument> GetJsonAsync(string relativePath, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, relativePath);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.UserAgent.ParseAdd("Gizmo86/1.1");
        using HttpResponseMessage response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is long length && length > MaximumJsonBytes)
            throw new InvalidDataException("Speedrun.com returned a response larger than the 2 MiB safety limit.");

        await using Stream source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var bounded = new MemoryStream();
        byte[] buffer = new byte[8192];
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (bounded.Length + read > MaximumJsonBytes)
                throw new InvalidDataException("Speedrun.com returned a response larger than the 2 MiB safety limit.");
            bounded.Write(buffer, 0, read);
        }
        try { return JsonDocument.Parse(bounded.ToArray(), new JsonDocumentOptions { MaxDepth = 32 }); }
        catch (JsonException error) { throw new InvalidDataException("Speedrun.com returned invalid JSON.", error); }
    }

    private static HttpClient CreateHttpClient() => new()
    {
        BaseAddress = ApiBase,
        Timeout = TimeSpan.FromSeconds(12)
    };

    private static string TimingValue(SpeedrunComTiming timing) => timing switch
    {
        SpeedrunComTiming.Realtime => "realtime",
        SpeedrunComTiming.RealtimeNoLoads => "realtime_noloads",
        SpeedrunComTiming.InGame => "ingame",
        _ => throw new ArgumentOutOfRangeException(nameof(timing))
    };

    internal static string TimingLabel(SpeedrunComTiming timing) => timing switch
    {
        SpeedrunComTiming.Realtime => "Realtime · loads included",
        SpeedrunComTiming.RealtimeNoLoads => "Realtime · loadless",
        SpeedrunComTiming.InGame => "In-game time",
        _ => "Unknown timing"
    };

    private static bool TryReadRunTime(JsonElement run, SpeedrunComTiming timing, out long ticks)
    {
        ticks = 0;
        if (!run.TryGetProperty("times", out JsonElement times) || times.ValueKind != JsonValueKind.Object) return false;
        string field = timing switch
        {
            SpeedrunComTiming.Realtime => "realtime_t",
            SpeedrunComTiming.RealtimeNoLoads => "realtime_noloads_t",
            SpeedrunComTiming.InGame => "ingame_t",
            _ => ""
        };
        if (field.Length == 0 || !times.TryGetProperty(field, out JsonElement seconds) ||
            seconds.ValueKind != JsonValueKind.Number || !seconds.TryGetDecimal(out decimal value) || value < 0 ||
            (timing == SpeedrunComTiming.InGame && value == 0 && ReadString(times, "ingame") is null)) return false;
        try
        {
            ticks = checked((long)decimal.Round(value * TimeSpan.TicksPerSecond, 0, MidpointRounding.AwayFromZero));
            return true;
        }
        catch (OverflowException) { return false; }
    }

    private static string ReadRunnerNames(JsonElement run, IReadOnlyDictionary<string, string> knownNames)
    {
        if (!run.TryGetProperty("players", out JsonElement players)) return "Unknown runner";
        if (players.ValueKind == JsonValueKind.Object && players.TryGetProperty("data", out JsonElement data)) players = data;
        if (players.ValueKind != JsonValueKind.Array) return "Unknown runner";
        string[] names = players.EnumerateArray().Select(player =>
        {
            string? direct = ReadString(player, "name") ?? ReadInternationalName(player);
            if (direct is not null) return direct;
            string? id = ReadString(player, "id");
            return id is not null && knownNames.TryGetValue(id, out string? name) ? name : null;
        }).Where(name => !string.IsNullOrWhiteSpace(name)).Cast<string>().ToArray();
        return names.Length == 0 ? "Unknown runner" : string.Join(" + ", names);
    }

    private static JsonElement RequiredDataObject(JsonElement root, string label)
    {
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("data", out JsonElement data) &&
            data.ValueKind == JsonValueKind.Object) return data;
        throw new InvalidDataException($"Speedrun.com returned no {label} data.");
    }

    private static JsonElement RequiredDataArray(JsonElement root, string label)
    {
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("data", out JsonElement data) &&
            data.ValueKind == JsonValueKind.Array) return data;
        throw new InvalidDataException($"Speedrun.com returned no {label} list.");
    }

    private static IEnumerable<JsonElement> ReadEmbeddedArray(JsonElement owner, string name)
    {
        if (!owner.TryGetProperty(name, out JsonElement collection) || collection.ValueKind != JsonValueKind.Object ||
            !collection.TryGetProperty("data", out JsonElement data) || data.ValueKind != JsonValueKind.Array)
            return [];
        return data.EnumerateArray().ToArray();
    }

    private static string RequiredString(JsonElement owner, string name) =>
        ReadString(owner, name) ?? throw new InvalidDataException($"Speedrun.com response is missing '{name}'.");

    private static string? ReadString(JsonElement owner, string name) =>
        owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty(name, out JsonElement value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string? ReadInternationalName(JsonElement owner)
    {
        if (ReadString(owner, "name") is string direct) return direct;
        if (owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty("names", out JsonElement names))
            return ReadString(names, "international") ?? ReadString(names, "japanese");
        return null;
    }

    private static bool ReadBoolean(JsonElement owner, string name) =>
        owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty(name, out JsonElement value) &&
        value.ValueKind == JsonValueKind.True;

    private static int ReadInt(JsonElement owner, string name) =>
        owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty(name, out JsonElement value) &&
        value.TryGetInt32(out int parsed) ? parsed : 0;

    private static string? ReadNestedString(JsonElement owner, string objectName, string propertyName) =>
        owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty(objectName, out JsonElement nested)
            ? ReadString(nested, propertyName) : null;

    private static string? ReadResourceId(JsonElement owner, string name)
    {
        if (owner.ValueKind != JsonValueKind.Object || !owner.TryGetProperty(name, out JsonElement resource)) return null;
        return resource.ValueKind == JsonValueKind.String ? resource.GetString() : ReadString(resource, "id");
    }

    private static string? ReadResourceName(JsonElement owner, string name) =>
        owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty(name, out JsonElement resource) && resource.ValueKind == JsonValueKind.Object
            ? ReadString(resource, "name") : null;

    private static string Escape(string value) => Uri.EscapeDataString(value);
}
