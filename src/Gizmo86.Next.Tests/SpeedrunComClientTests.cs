using System.Net;
using System.Text;
using Xunit;

public sealed class SpeedrunComClientTests
{
    [Fact]
    public void Timing_policy_requires_in_game_parity_even_when_settings_match()
    {
        Assert.Contains("not been verified", SpeedrunComTimingPolicy.DifferenceReason(SpeedrunComTiming.Realtime,
            precisionMode: true, includeLoads: true, pauseInBook: false, pauseOnFocusLoss: false)!);
        Assert.Contains("not been verified", SpeedrunComTimingPolicy.DifferenceReason(SpeedrunComTiming.RealtimeNoLoads,
            precisionMode: true, includeLoads: false, pauseInBook: false, pauseOnFocusLoss: false)!);
        Assert.Contains("frame-count", SpeedrunComTimingPolicy.DifferenceReason(SpeedrunComTiming.Realtime,
            precisionMode: false, includeLoads: true, pauseInBook: false, pauseOnFocusLoss: false)!);
        Assert.Contains("excludes", SpeedrunComTimingPolicy.DifferenceReason(SpeedrunComTiming.Realtime,
            precisionMode: true, includeLoads: false, pauseInBook: false, pauseOnFocusLoss: false)!);
        Assert.Contains("book menu", SpeedrunComTimingPolicy.DifferenceReason(SpeedrunComTiming.Realtime,
            precisionMode: true, includeLoads: true, pauseInBook: true, pauseOnFocusLoss: false)!);
        Assert.Contains("focus", SpeedrunComTimingPolicy.DifferenceReason(SpeedrunComTiming.Realtime,
            precisionMode: true, includeLoads: true, pauseInBook: false, pauseOnFocusLoss: true)!);
        Assert.Contains("same clock", SpeedrunComTimingPolicy.DifferenceReason(SpeedrunComTiming.InGame,
            precisionMode: true, includeLoads: true, pauseInBook: false, pauseOnFocusLoss: false)!);
    }

    [Fact]
    public async Task Catalog_reads_real_game_categories_levels_and_platforms()
    {
        using var client = CreateClient(_ => Json("""
            {"data":{"id":"stable-game","abbreviation":"ptle","weblink":"https://www.speedrun.com/ptle",
             "names":{"international":"Pitfall: The Lost Expedition"},
             "categories":{"data":[
               {"id":"any","name":"Any%","type":"per-game","weblink":"https://www.speedrun.com/ptle#Any","miscellaneous":false},
               {"id":"il","name":"Individual Level","type":"per-level","weblink":"https://www.speedrun.com/ptle/levels","miscellaneous":false}]},
             "levels":{"data":[{"id":"kaboom","name":"KaBOOM!"}]},
             "platforms":{"data":[{"id":"pc","name":"PC"},{"id":"console","name":"Console"}]}}}
            """));

        SpeedrunComGameCatalog catalog = await new SpeedrunComClient(client).LoadGameCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal("stable-game", catalog.GameId);
        Assert.Equal("Pitfall: The Lost Expedition", catalog.GameName);
        Assert.Equal(["per-game", "per-level"], catalog.Categories.Select(item => item.Type));
        Assert.Equal("KaBOOM!", Assert.Single(catalog.Levels).Name);
        Assert.Contains(catalog.Platforms, item => item.Name == "PC");
    }

    [Fact]
    public async Task Full_game_comparison_requests_and_uses_selected_timing_platform_and_rank()
    {
        var requested = new List<string>();
        using var client = CreateClient(request =>
        {
            requested.Add(request.RequestUri!.PathAndQuery);
            return Json("""
                {"data":{"weblink":"https://www.speedrun.com/ptle#Any","players":{"data":[{"id":"runner","names":{"international":"Avasam"}}]},
                 "platforms":{"data":[{"id":"pc","name":"PC"}]},"runs":[
                   {"place":1,"run":{"weblink":"https://www.speedrun.com/run/first","date":"2026-01-02","players":[{"rel":"user","id":"runner"}],"system":{"platform":"pc"},"times":{"realtime_t":1200.125,"realtime_noloads_t":1100.25,"ingame_t":0}}},
                   {"place":2,"run":{"id":"test1234","weblink":"https://www.speedrun.com/run/second","players":[{"rel":"guest","name":"Guest"}],"system":{"platform":"pc"},"times":{"realtime_t":1250.5,"realtime_noloads_t":1150.5,"ingame_t":0}}}]}}
                """);
        });
        var api = new SpeedrunComClient(client);
        var category = new SpeedrunComCategory("any", "Any%", "per-game", "https://www.speedrun.com/ptle#Any", false);
        var catalog = new SpeedrunComGameCatalog("stable-game", "Pitfall", "https://www.speedrun.com/ptle",
            [category], [], [new("pc", "PC")]);

        SpeedrunComComparison comparison = await api.LoadComparisonAsync(catalog, category,
            SpeedrunComTiming.RealtimeNoLoads, "pc", requestedRank: 2, TestContext.Current.CancellationToken);

        string path = Assert.Single(requested);
        Assert.Contains("timing=realtime_noloads", path);
        Assert.Contains("platform=pc", path);
        Assert.Equal(2, comparison.RequestedRank);
        SpeedrunComRun target = Assert.Single(comparison.Boards).Runs[1];
        Assert.Equal(2, target.Place);
        Assert.Equal("Guest", target.Player);
        var saved = SavedOnlineRun.From(comparison);
        Assert.NotNull(saved);
        Assert.Equal("test1234", saved.RunId);
        var board = comparison.Boards.Single();
        var other = target with { RunId = "other", Player = "Other" };
        var moved = comparison with { Boards = [board with { Runs = [other, target with { Place = 4 }] }] };
        var refreshed = saved.Refresh(moved);
        Assert.NotNull(refreshed);
        Assert.Equal(4, refreshed.RequestedRank);
        Assert.Equal(saved.RunId, SavedOnlineRun.From(refreshed)?.RunId);
        var tied = comparison with { Boards = [board with { Runs = [other, target] }] };
        Assert.Equal(saved.RunId, SavedOnlineRun.From(saved.Refresh(tied)!)?.RunId);
        Assert.Null(saved.Refresh(comparison with { Boards = [board with { Runs = [other] }] }));
        Assert.Null(saved.Refresh(comparison with { PlatformId = "different" }));
        Assert.Null(saved.Refresh(comparison with { Timing = SpeedrunComTiming.Realtime }));
        Assert.Null(saved.Refresh(comparison with { Category = comparison.Category with { Id = "other" } }));
        Assert.Equal(saved, System.Text.Json.JsonSerializer.Deserialize<SavedOnlineRun>(
            System.Text.Json.JsonSerializer.Serialize(saved)));
        Assert.Null(SavedOnlineRun.From(comparison with { RequestedRank = 1 }));
        Assert.Null(SavedOnlineRun.From(comparison with { Category = comparison.Category with { Type = "per-level" } }));
        Assert.Equal("PC", target.Platform);
        Assert.Equal(TimeSpan.FromSeconds(1150.5).Ticks, target.ElapsedTicks);
    }

    [Fact]
    public async Task Individual_level_category_uses_api_level_index_and_fetches_filtered_level_boards()
    {
        var requested = new List<string>();
        using var client = CreateClient(request =>
        {
            string path = request.RequestUri!.PathAndQuery;
            requested.Add(path);
            if (path.StartsWith("/api/v1/categories/il/records", StringComparison.Ordinal))
                return Json("""
                    {"data":[{"level":"l1"},{"level":{"id":"l2"}}]}
                    """);
            return Json("""
                {"data":{"weblink":"https://www.speedrun.com/ptle/levels","players":{"data":[{"id":"runner","names":{"international":"Runner"}}]},"platforms":{"data":[{"id":"pc","name":"PC"}]},"runs":[{"place":1,"run":{"players":[{"rel":"user","id":"runner"}],"system":{"platform":"pc"},"times":{"realtime_t":14.5,"realtime_noloads_t":13.25,"ingame_t":0}}}]}}
                """);
        });
        var api = new SpeedrunComClient(client);
        var category = new SpeedrunComCategory("il", "Individual Level", "per-level", "https://www.speedrun.com/ptle/levels", false);
        var catalog = new SpeedrunComGameCatalog("game", "Pitfall", "https://www.speedrun.com/ptle", [category],
            [new("l1", "KaBOOM!"), new("l2", "Pickaxe Race")], [new("pc", "PC")]);

        SpeedrunComComparison comparison = await api.LoadComparisonAsync(catalog, category,
            SpeedrunComTiming.RealtimeNoLoads, "pc", requestedRank: 1, TestContext.Current.CancellationToken);

        Assert.Equal(3, requested.Count);
        Assert.All(requested.Where(path => path.Contains("/leaderboards/", StringComparison.Ordinal)), path =>
        {
            Assert.Contains("timing=realtime_noloads", path);
            Assert.Contains("platform=pc", path);
            Assert.Contains("top=10", path);
        });
        Assert.Equal(["KaBOOM!", "Pickaxe Race"], comparison.Boards.Select(board => board.LevelName).OrderBy(name => name));
        Assert.All(comparison.Boards, board => Assert.Equal("Runner", Assert.Single(board.Runs).Player));
    }

    [Fact]
    public async Task Non_json_or_oversized_response_fails_with_clear_diagnostic()
    {
        using var invalid = CreateClient(_ => Json("not json"));
        InvalidDataException malformed = await Assert.ThrowsAsync<InvalidDataException>(
            () => new SpeedrunComClient(invalid).LoadGameCatalogAsync(TestContext.Current.CancellationToken));
        Assert.Contains("invalid JSON", malformed.Message, StringComparison.OrdinalIgnoreCase);

        using var oversized = new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new OversizedStream())
        })) { BaseAddress = new Uri("https://www.speedrun.com/api/v1/"), Timeout = TimeSpan.FromSeconds(1) };
        InvalidDataException tooLarge = await Assert.ThrowsAsync<InvalidDataException>(
            () => new SpeedrunComClient(oversized).LoadGameCatalogAsync(TestContext.Current.CancellationToken));
        Assert.Contains("2 MiB", tooLarge.Message);
    }

    private static HttpClient CreateClient(Func<HttpRequestMessage, HttpResponseMessage> response) =>
        new(new StubHandler(response)) { BaseAddress = new Uri("https://www.speedrun.com/api/v1/"), Timeout = TimeSpan.FromSeconds(2) };

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(response(request));
    }

    private sealed class OversizedStream : Stream
    {
        private long _remaining = 2 * 1024 * 1024 + 1;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => 2 * 1024 * 1024 + 1;
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = (int)Math.Min(count, _remaining);
            Array.Clear(buffer, offset, read);
            _remaining -= read;
            return read;
        }
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            int read = (int)Math.Min(buffer.Length, _remaining);
            buffer.Span[..read].Clear();
            _remaining -= read;
            return ValueTask.FromResult(read);
        }
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
