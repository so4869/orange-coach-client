using System.Net;
using System.Text.Json.Nodes;
using OrangeCoach.Core.Live;

namespace OrangeCoach.Core.Tests;

public class LiveDataSanitizerTests
{
    private static readonly string[] PlayerNameFields = ["riotId", "riotIdGameName", "riotIdTagLine", "summonerName"];
    private static readonly string[] SampleNames = ["OrangeMe", "AllyFox", "EnemyKing", "KR1", "0001", "EUW"];

    private static JsonObject LoadSample() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Samples", "allgamedata.json")))!.AsObject();

    [Fact]
    public void Marks_only_the_active_player_as_me()
    {
        var players = LiveDataSanitizer.Sanitize(LoadSample())["allPlayers"]!.AsArray();

        Assert.Equal(new[] { true, false, false }, players.Select(p => p!["isMe"]!.GetValue<bool>()).ToArray());
        Assert.Equal("Lee Sin", players[0]!["championName"]!.GetValue<string>());
    }

    [Fact]
    public void Removes_name_fields_from_players_and_active_player()
    {
        var result = LiveDataSanitizer.Sanitize(LoadSample());

        var active = result["activePlayer"]!.AsObject();
        Assert.All(PlayerNameFields, field => Assert.False(active.ContainsKey(field)));
        foreach (var player in result["allPlayers"]!.AsArray())
        {
            Assert.All(PlayerNameFields, field => Assert.False(player!.AsObject().ContainsKey(field)));
        }
    }

    [Fact]
    public void No_player_name_is_left_anywhere_in_the_output()
    {
        var json = LiveDataSanitizer.Sanitize(LoadSample()).ToJsonString();
        Assert.All(SampleNames, name => Assert.DoesNotContain(name, json));
    }

    [Fact]
    public void Drops_names_from_events_but_keeps_the_rest()
    {
        var events = LiveDataSanitizer.Sanitize(LoadSample())["events"]!["Events"]!.AsArray();

        Assert.Equal(9, events.Count);
        foreach (var e in events)
        {
            var obj = e!.AsObject();
            Assert.All(new[] { "KillerName", "VictimName", "Assisters", "Recipient", "Acer" }, f => Assert.False(obj.ContainsKey(f)));
            Assert.True(obj.ContainsKey("EventName"));
            Assert.True(obj.ContainsKey("EventTime"));
            Assert.True(obj.ContainsKey("EventID"));
        }
        var dragon = events[4]!.AsObject();
        Assert.Equal("Fire", dragon["DragonType"]!.GetValue<string>());
        Assert.Equal("False", dragon["Stolen"]!.GetValue<string>());
        Assert.Equal("Turret_T1_C_05_A", events[5]!["TurretKilled"]!.GetValue<string>());
        Assert.Equal("Barracks_T2_R1", events[6]!["InhibKilled"]!.GetValue<string>());
        Assert.Equal(2, events[7]!["KillStreak"]!.GetValue<int>());
        Assert.Equal("ORDER", events[8]!["AcingTeam"]!.GetValue<string>());
    }

    [Fact]
    public void Keeps_everything_else_as_is()
    {
        var original = LoadSample();
        var result = LiveDataSanitizer.Sanitize(original);

        Assert.True(JsonNode.DeepEquals(original["gameData"], result["gameData"]));
        Assert.True(JsonNode.DeepEquals(original["activePlayer"]!["championStats"], result["activePlayer"]!["championStats"]));
        Assert.True(JsonNode.DeepEquals(original["activePlayer"]!["fullRunes"], result["activePlayer"]!["fullRunes"]));
        Assert.Equal(1234.5, result["activePlayer"]!["currentGold"]!.GetValue<double>());
        for (var i = 0; i < 3; i++)
        {
            var before = original["allPlayers"]![i]!.AsObject();
            var after = result["allPlayers"]![i]!.AsObject();
            var expectedKeys = before.Select(p => p.Key).Except(PlayerNameFields).Append("isMe").Order();
            Assert.Equal(expectedKeys, after.Select(p => p.Key).Order());
            Assert.True(JsonNode.DeepEquals(before["items"], after["items"]));
            Assert.True(JsonNode.DeepEquals(before["scores"], after["scores"]));
            Assert.Equal(before["team"]!.GetValue<string>(), after["team"]!.GetValue<string>());
        }
    }

    [Fact]
    public void Does_not_modify_the_input()
    {
        var original = LoadSample();
        var copy = original.DeepClone();

        LiveDataSanitizer.Sanitize(original);

        Assert.True(JsonNode.DeepEquals(copy, original));
    }

    [Fact]
    public void Falls_back_to_summoner_name_when_riot_id_is_absent()
    {
        var data = JsonNode.Parse("""
            {
              "activePlayer": { "summonerName": "Me", "level": 3 },
              "allPlayers": [
                { "summonerName": "Other", "championName": "Garen" },
                { "summonerName": "Me", "championName": "Amumu" }
              ]
            }
            """)!.AsObject();

        var result = LiveDataSanitizer.Sanitize(data);

        Assert.Equal(
            """{"activePlayer":{"level":3},"allPlayers":[{"championName":"Garen","isMe":false},{"championName":"Amumu","isMe":true}]}""",
            result.ToJsonString());
    }

    [Fact]
    public void Matches_when_only_summoner_names_agree()
    {
        // activePlayer에는 riotId가 없고 allPlayers에만 있는 경우
        var data = JsonNode.Parse("""
            {
              "activePlayer": { "summonerName": "Me" },
              "allPlayers": [
                { "riotId": "Other#1", "summonerName": "Other" },
                { "riotId": "Me#KR1", "summonerName": "Me" }
              ]
            }
            """)!.AsObject();

        var players = LiveDataSanitizer.Sanitize(data)["allPlayers"]!.AsArray();

        Assert.Equal(new[] { false, true }, players.Select(p => p!["isMe"]!.GetValue<bool>()).ToArray());
    }

    [Fact]
    public void Without_active_player_nobody_is_me_and_names_are_still_removed()
    {
        var data = JsonNode.Parse("""
            {
              "allPlayers": [ { "riotId": "A#1", "summonerName": "A", "championName": "Garen" } ],
              "events": { "Events": [ { "EventName": "ChampionKill", "EventTime": 1.5, "KillerName": "A", "VictimName": "B", "Assisters": [] } ] }
            }
            """)!.AsObject();

        var result = LiveDataSanitizer.Sanitize(data);

        Assert.Equal(
            """{"allPlayers":[{"championName":"Garen","isMe":false}],"events":{"Events":[{"EventName":"ChampionKill","EventTime":1.5}]}}""",
            result.ToJsonString());
    }

    [Fact]
    public void Tolerates_missing_sections()
    {
        var result = LiveDataSanitizer.Sanitize(JsonNode.Parse("""{"gameData":{"gameTime":1}}""")!.AsObject());
        Assert.Equal("""{"gameData":{"gameTime":1}}""", result.ToJsonString());
    }
}

public class LiveDataClientTests
{
    [Fact]
    public void Uses_the_official_loopback_endpoint_with_a_two_second_timeout()
    {
        Assert.Equal("https://127.0.0.1:2999/liveclientdata/allgamedata", LiveDataClient.AllGameDataUri.AbsoluteUri);
        Assert.True(LiveDataClient.AllGameDataUri.IsLoopback);
        Assert.Equal(TimeSpan.FromSeconds(2), LiveDataClient.Timeout);
    }

    [Fact]
    public async Task Returns_data_when_the_game_answers()
    {
        var handler = new StubHandler(_ => StubHandler.Json(HttpStatusCode.OK, """{"gameData":{"gameTime":3.5}}"""));
        using var client = new LiveDataClient(handler);

        var result = await client.FetchAsync();

        Assert.Equal(LiveDataStatus.Ok, result.Status);
        Assert.True(result.GameRunning);
        Assert.Equal(3.5, result.Data!["gameData"]!["gameTime"]!.GetValue<double>());
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(LiveDataClient.AllGameDataUri, request.Uri);
    }

    [Fact]
    public async Task Connection_refused_means_no_game()
    {
        var handler = new StubHandler((_, _) => throw new HttpRequestException(HttpRequestError.ConnectionError, "refused"));
        using var client = new LiveDataClient(handler);

        var result = await client.FetchAsync();

        Assert.Equal(LiveDataStatus.NotRunning, result.Status);
        Assert.False(result.GameRunning);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task Timeout_means_no_game()
    {
        var handler = new StubHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var client = new LiveDataClient(handler);

        var started = DateTime.UtcNow;
        var result = await client.FetchAsync();

        Assert.Equal(LiveDataStatus.NotRunning, result.Status);
        Assert.InRange(DateTime.UtcNow - started, TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(10));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, """{"errorCode":"RESOURCE_NOT_FOUND"}""")]
    [InlineData(HttpStatusCode.InternalServerError, "")]
    [InlineData(HttpStatusCode.OK, "not json")]
    [InlineData(HttpStatusCode.OK, "[]")]
    public async Task Any_other_answer_means_a_game_is_running_but_not_ready(HttpStatusCode status, string body)
    {
        using var client = new LiveDataClient(new StubHandler(_ => StubHandler.Json(status, body)));

        var result = await client.FetchAsync();

        Assert.Equal(LiveDataStatus.NotReady, result.Status);
        Assert.True(result.GameRunning);
    }

    [Fact]
    public async Task Tls_or_protocol_failure_counts_as_running()
    {
        var handler = new StubHandler((_, _) => throw new HttpRequestException(HttpRequestError.SecureConnectionError, "tls"));
        using var client = new LiveDataClient(handler);

        Assert.True((await client.FetchAsync()).GameRunning);
    }

    [Fact]
    public async Task User_cancellation_is_not_swallowed()
    {
        var handler = new StubHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var client = new LiveDataClient(handler);
        using var cts = new CancellationTokenSource(50);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.FetchAsync(cts.Token));
    }
}

public class CaptureGateTests
{
    [Theory]
    [InlineData(LiveDataStatus.Ok)]
    [InlineData(LiveDataStatus.NotReady)]
    public async Task Never_captures_while_a_game_is_running(LiveDataStatus status)
    {
        var captured = false;

        var image = await CaptureGate.CaptureIfNoGameAsync(
            _ => Task.FromResult(new LiveDataResult(status, null)),
            _ =>
            {
                captured = true;
                return Task.FromResult(new byte[] { 1 });
            });

        Assert.Null(image);
        Assert.False(captured);
    }

    [Fact]
    public async Task Captures_when_no_game_is_running()
    {
        var image = await CaptureGate.CaptureIfNoGameAsync(
            _ => Task.FromResult(new LiveDataResult(LiveDataStatus.NotRunning, null)),
            _ => Task.FromResult(new byte[] { 1, 2 }));

        Assert.Equal(new byte[] { 1, 2 }, image);
    }

    [Fact]
    public async Task Does_not_capture_after_cancellation()
    {
        using var cts = new CancellationTokenSource();
        var captured = false;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CaptureGate.CaptureIfNoGameAsync(
            _ =>
            {
                cts.Cancel();
                return Task.FromResult(new LiveDataResult(LiveDataStatus.NotRunning, null));
            },
            _ =>
            {
                captured = true;
                return Task.FromResult(new byte[] { 1 });
            },
            cts.Token));

        Assert.False(captured);
    }
}
