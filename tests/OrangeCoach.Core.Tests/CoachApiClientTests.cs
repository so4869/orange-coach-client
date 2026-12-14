using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using OrangeCoach.Core.Api;

namespace OrangeCoach.Core.Tests;

public class CoachApiClientTests
{
    private const string UserJson =
        """{"username":"hyun","riotGameName":null,"riotTagLine":null,"region":"KR","model":"claude-fable-5-2","profileUpdatedAt":null}""";

    private const string LoginJson =
        """{"success":true,"message":null,"data":{"token":"tok-123","tokenType":"Bearer","user":""" + UserJson + "}}";

    private const string DoneStream =
        "event: status\ndata: {\"message\":\"분석 중\"}\n\n" +
        "event: delta\ndata: {\"text\":\"첫째 \"}\n\n" +
        "event: delta\ndata: {\"text\":\"둘째\"}\n\n" +
        "event: done\ndata: {\"used\":5,\"limit\":1000}\n\n";

    private static readonly Uri Base = new("https://coach.example.invalid");

    private static CoachApiClient NewClient(StubHandler handler, Uri? baseUri = null) =>
        new(baseUri ?? Base, new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan });

    /// <summary>login은 항상 성공시키고 나머지는 respond에 맡긴다.</summary>
    private static StubHandler HandlerAfterLogin(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) =>
        new((request, ct) => request.RequestUri!.AbsolutePath.EndsWith("/api/auth/login")
            ? Task.FromResult(StubHandler.Json(HttpStatusCode.OK, LoginJson))
            : respond(request, ct));

    private static StubHandler HandlerAfterLogin(Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        HandlerAfterLogin((request, _) => Task.FromResult(respond(request)));

    private static async Task<List<AdviceEvent>> CollectAsync(IAsyncEnumerable<AdviceEvent> events)
    {
        var list = new List<AdviceEvent>();
        await foreach (var e in events)
        {
            list.Add(e);
        }
        return list;
    }

    [Fact]
    public void Rejects_non_https_base()
    {
        Assert.Throws<ArgumentException>(() => new CoachApiClient(new Uri("http://coach.example.invalid"), new HttpClient()));
    }

    [Fact]
    public async Task Login_posts_credentials_without_token_and_keeps_token_in_memory()
    {
        var handler = HandlerAfterLogin(_ => StubHandler.Json(HttpStatusCode.OK, """{"success":true,"message":null,"data":""" + UserJson + "}"));
        using var client = NewClient(handler);

        var user = await client.LoginAsync("hyun", "pw!1");
        Assert.Equal("hyun", user.Username);
        Assert.Equal("claude-fable-5-2", user.Model);
        Assert.Null(user.RiotGameName);
        Assert.True(client.IsLoggedIn);

        var login = handler.Requests[0];
        Assert.Equal(HttpMethod.Post, login.Method);
        Assert.Equal("https://coach.example.invalid/api/auth/login", login.Uri!.AbsoluteUri);
        Assert.Null(login.Authorization);
        using (var body = JsonDocument.Parse(login.BodyText))
        {
            Assert.Equal("hyun", body.RootElement.GetProperty("username").GetString());
            Assert.Equal("pw!1", body.RootElement.GetProperty("password").GetString());
        }

        await client.GetMeAsync();
        var me = handler.Requests[1];
        Assert.Equal(HttpMethod.Get, me.Method);
        Assert.Equal("https://coach.example.invalid/api/auth/me", me.Uri!.AbsoluteUri);
        Assert.Equal("Bearer tok-123", me.Authorization);
    }

    [Fact]
    public async Task Login_failure_reports_server_message()
    {
        var handler = new StubHandler(_ => StubHandler.Json(HttpStatusCode.Unauthorized,
            """{"success":false,"message":"아이디나 비밀번호가 올바르지 않습니다.","data":null}"""));
        using var client = NewClient(handler);

        var e = await Assert.ThrowsAsync<ApiException>(() => client.LoginAsync("hyun", "wrong"));
        Assert.Equal(ApiErrorKind.Unauthorized, e.Kind);
        Assert.Equal("아이디나 비밀번호가 올바르지 않습니다.", e.Message);
        Assert.False(client.IsLoggedIn);
    }

    [Fact]
    public async Task Calls_without_login_do_not_reach_the_server()
    {
        var handler = new StubHandler(_ => StubHandler.Json(HttpStatusCode.OK, "{}"));
        using var client = NewClient(handler);

        var e = await Assert.ThrowsAsync<ApiException>(() => client.GetUsageAsync());
        Assert.Equal(ApiErrorKind.Unauthorized, e.Kind);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Http_401_drops_the_token()
    {
        var handler = HandlerAfterLogin(_ => StubHandler.Json(HttpStatusCode.Unauthorized,
            """{"success":false,"message":"expired","data":null}"""));
        using var client = NewClient(handler);
        await client.LoginAsync("hyun", "pw");

        var e = await Assert.ThrowsAsync<ApiException>(() => client.GetUsageAsync());
        Assert.Equal(ApiErrorKind.Unauthorized, e.Kind);
        Assert.Equal(HttpStatusCode.Unauthorized, e.StatusCode);
        Assert.False(client.IsLoggedIn);
    }

    [Fact]
    public async Task Stream_401_drops_the_token()
    {
        var handler = HandlerAfterLogin(_ => StubHandler.Json(HttpStatusCode.Unauthorized,
            """{"success":false,"message":"expired","data":null}"""));
        using var client = NewClient(handler);
        await client.LoginAsync("hyun", "pw");

        var e = await Assert.ThrowsAsync<ApiException>(() => CollectAsync(client.ChatAsync(1, "q")));
        Assert.Equal(ApiErrorKind.Unauthorized, e.Kind);
        Assert.False(client.IsLoggedIn);
    }

    [Fact]
    public async Task Settings_usage_profile_and_game_calls_follow_the_contract()
    {
        var handler = HandlerAfterLogin(request => request.RequestUri!.AbsolutePath switch
        {
            "/base/api/me/settings" => StubHandler.Json(HttpStatusCode.OK,
                """{"success":true,"message":null,"data":{"username":"hyun","riotGameName":"Orange","riotTagLine":"KR1","region":"KR","model":"claude-opus-5-5","profileUpdatedAt":"2026-12-14T06:00:00Z"}}"""),
            "/base/api/me/usage" => StubHandler.Json(HttpStatusCode.OK,
                """{"success":true,"message":null,"data":{"date":"2026-12-14","used":7,"limit":1000}}"""),
            "/base/api/me/profile/refresh" => StubHandler.Json(HttpStatusCode.OK,
                """{"success":true,"message":null,"data":{"updatedAt":"2026-12-14T06:00:00Z","summary":"리 신 20판"}}"""),
            "/base/api/games" => StubHandler.Json(HttpStatusCode.OK, """{"success":true,"message":null,"data":{"id":42}}"""),
            _ => StubHandler.Json(HttpStatusCode.NotFound, """{"success":false,"message":"없음","data":null}"""),
        });
        // 주소에 경로가 붙어 있어도 그 뒤에 /api를 붙인다.
        using var client = NewClient(handler, new Uri("https://coach.example.invalid/base/"));
        await client.LoginAsync("hyun", "pw");

        var user = await client.SaveSettingsAsync(new UserSettingsRequest
        {
            RiotGameName = "Orange", RiotTagLine = "KR1", Region = "KR", Model = "claude-opus-5-5",
        });
        Assert.Equal("claude-opus-5-5", user.Model);
        Assert.Equal("2026-12-14T06:00:00Z", user.ProfileUpdatedAt);
        var put = handler.Requests[1];
        Assert.Equal(HttpMethod.Put, put.Method);
        using (var body = JsonDocument.Parse(put.BodyText))
        {
            var names = body.RootElement.EnumerateObject().Select(p => p.Name).Order().ToArray();
            Assert.Equal(new[] { "model", "region", "riotGameName", "riotTagLine" }, names);
        }

        var usage = await client.GetUsageAsync();
        Assert.Equal((7, 1000, "2026-12-14"), (usage.Used, usage.Limit, usage.Date));

        var profile = await client.RefreshProfileAsync();
        Assert.Equal("리 신 20판", profile.Summary);
        Assert.Equal(HttpMethod.Post, handler.Requests[3].Method);

        Assert.Equal(42, await client.CreateGameAsync());
        var create = handler.Requests[4];
        Assert.Equal(HttpMethod.Post, create.Method);
        Assert.Null(create.Body);
        Assert.All(handler.Requests.Skip(1), r => Assert.Equal("Bearer tok-123", r.Authorization));
    }

    [Fact]
    public async Task Error_response_without_body_still_gives_a_message()
    {
        var handler = HandlerAfterLogin(_ => new HttpResponseMessage(HttpStatusCode.BadGateway));
        using var client = NewClient(handler);
        await client.LoginAsync("hyun", "pw");

        var e = await Assert.ThrowsAsync<ApiException>(() => client.CreateGameAsync());
        Assert.Equal(ApiErrorKind.Http, e.Kind);
        Assert.Equal(HttpStatusCode.BadGateway, e.StatusCode);
        Assert.Contains("502", e.Message);
    }

    [Fact]
    public async Task Success_false_with_http_200_is_an_error()
    {
        var handler = HandlerAfterLogin(_ => StubHandler.Json(HttpStatusCode.OK, """{"success":false,"message":"안 됩니다.","data":null}"""));
        using var client = NewClient(handler);
        await client.LoginAsync("hyun", "pw");

        var e = await Assert.ThrowsAsync<ApiException>(() => client.GetUsageAsync());
        Assert.Equal("안 됩니다.", e.Message);
    }

    [Fact]
    public async Task Connection_failure_is_a_network_error()
    {
        var handler = new StubHandler((_, _) => throw new HttpRequestException("refused"));
        using var client = NewClient(handler);

        var e = await Assert.ThrowsAsync<ApiException>(() => client.LoginAsync("hyun", "pw"));
        Assert.Equal(ApiErrorKind.Network, e.Kind);
    }

    [Fact]
    public async Task Slow_response_times_out()
    {
        var handler = new StubHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var client = NewClient(handler);
        client.RequestTimeout = TimeSpan.FromMilliseconds(50);

        var e = await Assert.ThrowsAsync<ApiException>(() => client.LoginAsync("hyun", "pw"));
        Assert.Equal(ApiErrorKind.Timeout, e.Kind);
    }

    [Fact]
    public async Task Chat_streams_events_until_done()
    {
        var handler = HandlerAfterLogin(_ => StubHandler.Sse(DoneStream));
        using var client = NewClient(handler);
        await client.LoginAsync("hyun", "pw");

        var events = await CollectAsync(client.ChatAsync(42, "  다음 템은?  "));

        Assert.Equal(
            [
                new AdviceEvent.Status("분석 중"),
                new AdviceEvent.Delta("첫째 "),
                new AdviceEvent.Delta("둘째"),
                new AdviceEvent.Done(5, 1000),
            ],
            events);
        var request = handler.Requests[1];
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://coach.example.invalid/api/games/42/chat", request.Uri!.AbsoluteUri);
        Assert.Equal("Bearer tok-123", request.Authorization);
        Assert.Contains("text/event-stream", request.Accept);
        Assert.Contains("application/json", request.Accept);
    }

    [Fact]
    public async Task Chat_with_question_only_sends_just_the_question_part()
    {
        var handler = HandlerAfterLogin(_ => StubHandler.Sse(DoneStream));
        using var client = NewClient(handler);
        await client.LoginAsync("hyun", "pw");

        await CollectAsync(client.ChatAsync(42, "  첫 줄\r\n둘째 줄  "));

        var request = handler.Requests[1];
        var parts = MultipartParts.Parse(request);
        Assert.Equal(new[] { "question" }, parts.Select(p => p.Name).ToArray());
        Assert.Equal("첫 줄\n둘째 줄", parts[0].Text);
        Assert.Null(parts[0].FileName);
        Assert.StartsWith("text/plain", parts[0].ContentType);
    }

    [Fact]
    public async Task Chat_sends_attached_image_and_live_data_as_parts()
    {
        var handler = HandlerAfterLogin(_ => StubHandler.Sse(DoneStream));
        using var client = NewClient(handler);
        await client.LoginAsync("hyun", "pw");
        byte[] image = [0xFF, 0xD8, 0xFF, 0xE0, 0x0D, 0x0A, 0x00, 0xFF, 0xD9];
        var liveData = JsonNode.Parse("""{"gameData":{"gameTime":12.5},"allPlayers":[{"championName":"아리","isMe":true}]}""")!;

        await CollectAsync(client.ChatAsync(7, "지금 뭐 사야 해?", image, CoachApiClient.JpegContentType, liveData));

        var request = handler.Requests[1];
        Assert.Equal("https://coach.example.invalid/api/games/7/chat", request.Uri!.AbsoluteUri);
        Assert.StartsWith("multipart/form-data", request.ContentType);
        var parts = MultipartParts.Parse(request);
        Assert.Equal(new[] { "question", "image", "liveData" }, parts.Select(p => p.Name).ToArray());

        Assert.Equal("지금 뭐 사야 해?", parts[0].Text);

        Assert.Equal("screen.jpg", parts[1].FileName);
        Assert.Equal("image/jpeg", parts[1].ContentType);
        Assert.Equal(image, parts[1].Body);

        Assert.Null(parts[2].FileName);
        Assert.StartsWith("text/plain", parts[2].ContentType);
        Assert.True(JsonNode.DeepEquals(liveData, JsonNode.Parse(parts[2].Text)));
    }

    [Fact]
    public async Task Chat_supports_png_and_live_data_without_image()
    {
        var handler = HandlerAfterLogin(_ => StubHandler.Sse(DoneStream));
        using var client = NewClient(handler);
        await client.LoginAsync("hyun", "pw");

        await CollectAsync(client.ChatAsync(7, "q", [1, 2, 3], CoachApiClient.PngContentType));
        await CollectAsync(client.ChatAsync(7, "q", sanitizedLiveData: JsonNode.Parse("{}")));

        var withPng = MultipartParts.Parse(handler.Requests[1]);
        Assert.Equal(new[] { "question", "image" }, withPng.Select(p => p.Name).ToArray());
        Assert.Equal("screen.png", withPng[1].FileName);
        Assert.Equal("image/png", withPng[1].ContentType);

        var withLive = MultipartParts.Parse(handler.Requests[2]);
        Assert.Equal(new[] { "question", "liveData" }, withLive.Select(p => p.Name).ToArray());
        Assert.Equal("{}", withLive[1].Text);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \r\n  ")]
    public async Task Chat_requires_a_question(string? question)
    {
        var handler = HandlerAfterLogin(_ => StubHandler.Sse(DoneStream));
        using var client = NewClient(handler);
        await client.LoginAsync("hyun", "pw");

        Assert.Throws<ArgumentException>(() => client.ChatAsync(7, question!));
        Assert.Single(handler.Requests); // login만 나갔다
    }

    [Fact]
    public async Task Chat_question_is_limited_to_2000_characters()
    {
        var handler = HandlerAfterLogin(_ => StubHandler.Sse(DoneStream));
        using var client = NewClient(handler);
        await client.LoginAsync("hyun", "pw");

        Assert.Throws<ArgumentException>(() => client.ChatAsync(7, new string('가', 2001)));
        Assert.Single(handler.Requests);

        await CollectAsync(client.ChatAsync(7, new string('가', 2000)));
        Assert.Equal(2000, MultipartParts.Parse(handler.Requests[1])[0].Text.Length);
    }

    [Fact]
    public async Task Chat_rejects_other_image_types_and_missing_type()
    {
        var handler = HandlerAfterLogin(_ => StubHandler.Sse(DoneStream));
        using var client = NewClient(handler);
        await client.LoginAsync("hyun", "pw");

        Assert.Throws<ArgumentException>(() => client.ChatAsync(7, "q", [1], "image/gif"));
        Assert.Throws<ArgumentException>(() => client.ChatAsync(7, "q", [1]));
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Chat_without_login_does_not_reach_the_server()
    {
        var handler = new StubHandler(_ => StubHandler.Sse(DoneStream));
        using var client = NewClient(handler);

        var e = await Assert.ThrowsAsync<ApiException>(() => CollectAsync(client.ChatAsync(7, "q")));
        Assert.Equal(ApiErrorKind.Unauthorized, e.Kind);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Chat_validation_error_from_server_is_reported()
    {
        var handler = HandlerAfterLogin(_ => StubHandler.Json(HttpStatusCode.BadRequest,
            """{"success":false,"message":"질문은 2000자 이하여야 합니다.","data":null}"""));
        using var client = NewClient(handler);
        await client.LoginAsync("hyun", "pw");

        var e = await Assert.ThrowsAsync<ApiException>(() => CollectAsync(client.ChatAsync(7, "q")));
        Assert.Equal(ApiErrorKind.Http, e.Kind);
        Assert.Equal(HttpStatusCode.BadRequest, e.StatusCode);
        Assert.Equal("질문은 2000자 이하여야 합니다.", e.Message);
        Assert.True(client.IsLoggedIn);
    }

    [Fact]
    public async Task In_game_sends_live_data_and_null_note()
    {
        var handler = HandlerAfterLogin(_ => StubHandler.Sse(DoneStream));
        using var client = NewClient(handler);
        await client.LoginAsync("hyun", "pw");
        var liveData = JsonNode.Parse("""{"gameData":{"gameTime":12.5},"allPlayers":[{"championName":"Ahri","isMe":true}]}""")!;

        await CollectAsync(client.InGameAsync(7, liveData, "   "));

        var request = handler.Requests[1];
        Assert.Equal("https://coach.example.invalid/api/games/7/in-game", request.Uri!.AbsoluteUri);
        var body = JsonNode.Parse(request.BodyText)!.AsObject();
        Assert.Equal(new[] { "liveData", "note" }, body.Select(p => p.Key).ToArray());
        Assert.Null(body["note"]);
        Assert.True(JsonNode.DeepEquals(liveData, body["liveData"]));
    }

    [Fact]
    public async Task In_game_sends_trimmed_note()
    {
        var handler = HandlerAfterLogin(_ => StubHandler.Sse(DoneStream));
        using var client = NewClient(handler);
        await client.LoginAsync("hyun", "pw");

        await CollectAsync(client.InGameAsync(7, JsonNode.Parse("{}")!, " 한타가 약함 "));

        Assert.Equal("한타가 약함", JsonNode.Parse(handler.Requests[1].BodyText)!["note"]!.GetValue<string>());
    }

    [Fact]
    public async Task Champ_select_uploads_image_part_and_note()
    {
        var handler = HandlerAfterLogin(_ => StubHandler.Sse(DoneStream));
        using var client = NewClient(handler);
        await client.LoginAsync("hyun", "pw");
        byte[] image = [0xFF, 0xD8, 0xFF, 0xE0, 0x01, 0x02, 0x03, 0xFF, 0xD9];

        var events = await CollectAsync(client.ChampSelectAsync(9, image, CoachApiClient.JpegContentType, "정글 배정됨"));

        Assert.IsType<AdviceEvent.Done>(events[^1]);
        var request = handler.Requests[1];
        Assert.Equal("https://coach.example.invalid/api/games/9/champ-select", request.Uri!.AbsoluteUri);
        Assert.StartsWith("multipart/form-data", request.ContentType);
        var latin1 = Encoding.Latin1.GetString(request.Body!);
        Assert.Contains("Content-Disposition: form-data; name=\"image\"; filename=\"champ-select.jpg\"", latin1);
        Assert.Contains("Content-Type: image/jpeg", latin1);
        Assert.Contains(Encoding.Latin1.GetString(image), latin1);
        Assert.Contains("Content-Disposition: form-data; name=\"note\"", latin1);
        Assert.Contains("정글 배정됨", request.BodyText);
    }

    [Fact]
    public async Task Champ_select_omits_empty_note_and_supports_png()
    {
        var handler = HandlerAfterLogin(_ => StubHandler.Sse(DoneStream));
        using var client = NewClient(handler);
        await client.LoginAsync("hyun", "pw");

        await CollectAsync(client.ChampSelectAsync(9, [1, 2, 3], CoachApiClient.PngContentType, " "));

        var latin1 = Encoding.Latin1.GetString(handler.Requests[1].Body!);
        Assert.Contains("filename=\"champ-select.png\"", latin1);
        Assert.Contains("Content-Type: image/png", latin1);
        Assert.DoesNotContain("name=\"note\"", latin1);
    }

    [Fact]
    public async Task Champ_select_rejects_other_image_types()
    {
        using var client = NewClient(new StubHandler(_ => StubHandler.Sse(DoneStream)));
        Assert.Throws<ArgumentException>(() => client.ChampSelectAsync(9, [1], "image/gif", null));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Daily_limit_comes_back_as_json_error_not_sse()
    {
        var handler = HandlerAfterLogin(_ => StubHandler.Json(HttpStatusCode.TooManyRequests,
            """{"success":false,"message":"오늘 사용량 1000회를 모두 썼습니다.","data":null}"""));
        using var client = NewClient(handler);
        await client.LoginAsync("hyun", "pw");

        var e = await Assert.ThrowsAsync<ApiException>(() => CollectAsync(client.ChatAsync(1, "q")));
        Assert.Equal(ApiErrorKind.Http, e.Kind);
        Assert.Equal(HttpStatusCode.TooManyRequests, e.StatusCode);
        Assert.Equal("오늘 사용량 1000회를 모두 썼습니다.", e.Message);
        Assert.True(client.IsLoggedIn);
    }

    [Fact]
    public async Task Error_event_ends_the_stream()
    {
        var handler = HandlerAfterLogin(_ => StubHandler.Sse(
            "event: delta\ndata: {\"text\":\"a\"}\n\n" +
            "event: error\ndata: {\"message\":\"모델 호출에 실패했습니다.\"}\n\n" +
            "event: delta\ndata: {\"text\":\"never\"}\n\n"));
        using var client = NewClient(handler);
        await client.LoginAsync("hyun", "pw");

        var events = await CollectAsync(client.ChatAsync(1, "q"));
        Assert.Equal([new AdviceEvent.Delta("a"), new AdviceEvent.Error("모델 호출에 실패했습니다.")], events);
    }

    [Fact]
    public async Task Stream_that_ends_without_done_is_reported()
    {
        var handler = HandlerAfterLogin(_ => StubHandler.Sse("event: delta\ndata: {\"text\":\"a\"}\n\n"));
        using var client = NewClient(handler);
        await client.LoginAsync("hyun", "pw");

        var received = new List<AdviceEvent>();
        var e = await Assert.ThrowsAsync<ApiException>(async () =>
        {
            await foreach (var advice in client.ChatAsync(1, "q"))
            {
                received.Add(advice);
            }
        });
        Assert.Equal(ApiErrorKind.Protocol, e.Kind);
        Assert.Equal([new AdviceEvent.Delta("a")], received);
    }

    [Fact]
    public async Task Success_status_with_json_body_is_not_treated_as_a_stream()
    {
        var handler = HandlerAfterLogin(_ => StubHandler.Json(HttpStatusCode.OK, """{"success":true,"message":null,"data":null}"""));
        using var client = NewClient(handler);
        await client.LoginAsync("hyun", "pw");

        var e = await Assert.ThrowsAsync<ApiException>(() => CollectAsync(client.ChatAsync(1, "q")));
        Assert.Equal(ApiErrorKind.Protocol, e.Kind);
    }

    [Fact]
    public async Task Stream_can_be_cancelled_midway()
    {
        // delta 하나를 보낸 뒤 멈춰 있는 stream
        var pipe = new System.IO.Pipelines.Pipe();
        await pipe.Writer.WriteAsync(Encoding.UTF8.GetBytes("event: delta\ndata: {\"text\":\"a\"}\n\n"));
        var handler = HandlerAfterLogin(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(pipe.Reader.AsStream()) };
            response.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/event-stream");
            return response;
        });
        using var client = NewClient(handler);
        await client.LoginAsync("hyun", "pw");
        using var cts = new CancellationTokenSource();

        var received = new List<AdviceEvent>();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var advice in client.ChatAsync(1, "q", cancellationToken: cts.Token))
            {
                received.Add(advice);
                cts.Cancel();
            }
        });
        Assert.Equal([new AdviceEvent.Delta("a")], received);
        await pipe.Writer.CompleteAsync();
    }

    [Fact]
    public async Task Stalled_stream_hits_the_stream_timeout()
    {
        var pipe = new System.IO.Pipelines.Pipe();
        var handler = HandlerAfterLogin(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(pipe.Reader.AsStream()) };
            response.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/event-stream");
            return response;
        });
        using var client = NewClient(handler);
        await client.LoginAsync("hyun", "pw");
        client.StreamTimeout = TimeSpan.FromMilliseconds(100);

        var e = await Assert.ThrowsAsync<ApiException>(() => CollectAsync(client.ChatAsync(1, "q")));
        Assert.Equal(ApiErrorKind.Timeout, e.Kind);
        await pipe.Writer.CompleteAsync();
    }

    [Fact]
    public void Default_timeouts_allow_two_minute_answers()
    {
        using var client = NewClient(new StubHandler(_ => StubHandler.Sse(DoneStream)));
        Assert.True(client.StreamTimeout >= TimeSpan.FromMinutes(2));
        using var http = ServerHttp.Create(ignoreCertificateErrors: false);
        Assert.Equal(Timeout.InfiniteTimeSpan, http.Timeout);
    }
}
