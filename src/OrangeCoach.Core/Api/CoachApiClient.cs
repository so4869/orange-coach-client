using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Security.Authentication;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using OrangeCoach.Core.Chat;

namespace OrangeCoach.Core.Api;

/// <summary>orange-coach server 호출. token은 이 객체의 memory에만 둔다.</summary>
public sealed class CoachApiClient : IDisposable
{
    public const string JpegContentType = "image/jpeg";
    public const string PngContentType = "image/png";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private readonly HttpClient _http;
    private readonly string _base;
    private string? _token;

    public CoachApiClient(Uri baseUri, HttpClient http)
    {
        ArgumentNullException.ThrowIfNull(baseUri);
        ArgumentNullException.ThrowIfNull(http);
        if (!baseUri.IsAbsoluteUri || baseUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("server URL은 https:// 로 시작해야 합니다.", nameof(baseUri));
        }
        _base = baseUri.AbsoluteUri.TrimEnd('/');
        _http = http;
    }

    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>전적 갱신은 server가 수집과 요약을 마칠 때까지 기다린다.</summary>
    public TimeSpan ProfileRefreshTimeout { get; set; } = TimeSpan.FromSeconds(150);

    /// <summary>답변 stream 전체에 거는 상한. 정상 응답(최대 약 2분)보다 길게 둔다.</summary>
    public TimeSpan StreamTimeout { get; set; } = TimeSpan.FromMinutes(5);

    public bool IsLoggedIn => _token is not null;

    public void Logout() => _token = null;

    public void Dispose()
    {
        _token = null;
        _http.Dispose();
    }

    public async Task<User> LoginAsync(string username, string password, CancellationToken cancellationToken = default)
    {
        _token = null;
        var result = await SendAsync<LoginResult>(
            HttpMethod.Post, "/api/auth/login",
            new LoginRequest { Username = username, Password = password },
            authorized: false, RequestTimeout, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrEmpty(result.Token) || result.User is null)
        {
            throw new ApiException(ApiErrorKind.Protocol, "server 응답을 읽지 못했습니다.");
        }
        _token = result.Token;
        return result.User;
    }

    public Task<User> GetMeAsync(CancellationToken cancellationToken = default) =>
        SendAsync<User>(HttpMethod.Get, "/api/auth/me", null, true, RequestTimeout, cancellationToken);

    public Task<User> SaveSettingsAsync(UserSettingsRequest settings, CancellationToken cancellationToken = default) =>
        SendAsync<User>(HttpMethod.Put, "/api/me/settings", settings, true, RequestTimeout, cancellationToken);

    public Task<ProfileRefreshResult> RefreshProfileAsync(CancellationToken cancellationToken = default) =>
        SendAsync<ProfileRefreshResult>(HttpMethod.Post, "/api/me/profile/refresh", null, true, ProfileRefreshTimeout, cancellationToken);

    public Task<Usage> GetUsageAsync(CancellationToken cancellationToken = default) =>
        SendAsync<Usage>(HttpMethod.Get, "/api/me/usage", null, true, RequestTimeout, cancellationToken);

    public async Task<long> CreateGameAsync(CancellationToken cancellationToken = default)
    {
        var game = await SendAsync<GameCreated>(HttpMethod.Post, "/api/games", null, true, RequestTimeout, cancellationToken)
            .ConfigureAwait(false);
        return game.Id;
    }

    /// <summary>챔피언 선택 화면 이미지를 올리고 답변 stream을 받는다.</summary>
    public IAsyncEnumerable<AdviceEvent> ChampSelectAsync(
        long gameId, byte[] image, string contentType, string? note, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(image);
        var extension = ImageExtension(contentType);
        var noteText = ChatRules.NormalizeText(note);
        return StreamAsync($"/api/games/{gameId}/champ-select", () =>
        {
            var form = new MultipartFormDataContent();
            form.Add(ImagePart(image, contentType, $"champ-select.{extension}"));
            if (noteText.Length > 0)
            {
                form.Add(TextPart("note", noteText));
            }
            return form;
        }, cancellationToken);
    }

    /// <summary>이름을 지운 Live Client Data를 보내고 답변 stream을 받는다.</summary>
    public IAsyncEnumerable<AdviceEvent> InGameAsync(
        long gameId, JsonNode sanitizedLiveData, string? note, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sanitizedLiveData);
        var noteText = ChatRules.NormalizeText(note);
        var body = new InGameRequest
        {
            LiveData = sanitizedLiveData,
            Note = noteText.Length == 0 ? null : noteText,
        };
        return StreamAsync($"/api/games/{gameId}/in-game", () => JsonContent.Create(body, options: JsonOptions), cancellationToken);
    }

    /// <summary>
    /// 대화 메시지를 보내고 답변 stream을 받는다. 같은 게임 번호의 대화와 추천은 server에서 맥락이 이어진다.
    /// image와 sanitizedLiveData는 사용자가 첨부했을 때만 넣는다.
    /// </summary>
    public IAsyncEnumerable<AdviceEvent> ChatAsync(
        long gameId,
        string question,
        byte[]? image = null,
        string? imageContentType = null,
        JsonNode? sanitizedLiveData = null,
        CancellationToken cancellationToken = default)
    {
        if (!ChatRules.TryNormalizeQuestion(question, out var questionText, out var error))
        {
            throw new ArgumentException(error, nameof(question));
        }
        var extension = image is null ? null : ImageExtension(imageContentType);
        var liveDataJson = sanitizedLiveData?.ToJsonString();
        return StreamAsync($"/api/games/{gameId}/chat", () =>
        {
            var form = new MultipartFormDataContent();
            form.Add(TextPart("question", questionText));
            if (image is not null)
            {
                form.Add(ImagePart(image, imageContentType!, $"screen.{extension}"));
            }
            if (liveDataJson is not null)
            {
                form.Add(TextPart("liveData", liveDataJson));
            }
            return form;
        }, cancellationToken);
    }

    private static string ImageExtension(string? contentType) => contentType switch
    {
        JpegContentType => "jpg",
        PngContentType => "png",
        _ => throw new ArgumentException("이미지는 JPEG나 PNG여야 합니다.", nameof(contentType)),
    };

    // multipart의 이름은 따옴표로 감싼 기본 형태로 보낸다. (.NET 기본값은 따옴표가 없고 filename*을 덧붙인다)
    private static ByteArrayContent ImagePart(byte[] image, string contentType, string fileName)
    {
        var part = new ByteArrayContent(image);
        part.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        part.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data")
        {
            Name = "\"image\"",
            FileName = $"\"{fileName}\"",
        };
        return part;
    }

    private static StringContent TextPart(string name, string text)
    {
        var part = new StringContent(text, Encoding.UTF8);
        part.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data") { Name = $"\"{name}\"" };
        return part;
    }

    private HttpRequestMessage NewRequest(HttpMethod method, string path, bool authorized, string accept)
    {
        if (authorized && _token is null)
        {
            throw new ApiException(ApiErrorKind.Unauthorized, "로그인이 필요합니다.");
        }
        var request = new HttpRequestMessage(method, _base + path);
        request.Headers.TryAddWithoutValidation("Accept", accept);
        if (authorized)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        }
        return request;
    }

    private async Task<T> SendAsync<T>(
        HttpMethod method, string path, object? body, bool authorized, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var request = NewRequest(method, path, authorized, "application/json");
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType(), options: JsonOptions);
        }
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);
        try
        {
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token)
                .ConfigureAwait(false);
            var text = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            var envelope = ParseEnvelope<T>(text);
            if (!response.IsSuccessStatusCode || envelope is not { Success: true })
            {
                throw ErrorFor(response.StatusCode, envelope?.Message, authorized);
            }
            return envelope.Data ?? throw new ApiException(ApiErrorKind.Protocol, "server 응답을 읽지 못했습니다.", response.StatusCode);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ApiException(ApiErrorKind.Timeout, "server 응답 시간이 초과되었습니다.");
        }
        catch (Exception e) when (e is HttpRequestException or IOException)
        {
            throw NetworkError(e);
        }
    }

    private async IAsyncEnumerable<AdviceEvent> StreamAsync(
        string path, Func<HttpContent> createContent, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // Accept에 JSON도 넣어야 server가 오류를 JSON으로 돌려줄 수 있다.
        using var request = NewRequest(HttpMethod.Post, path, authorized: true, "text/event-stream, application/json");
        request.Content = createContent();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(StreamTimeout);

        using var response = await OpenStreamAsync(request, cts.Token, cancellationToken).ConfigureAwait(false);
        var stream = await response.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(false);
        var events = SseParser.ReadAsync(stream, cts.Token).GetAsyncEnumerator(cts.Token);
        try
        {
            while (true)
            {
                SseEvent sse;
                try
                {
                    if (!await events.MoveNextAsync().ConfigureAwait(false))
                    {
                        break;
                    }
                    sse = events.Current;
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new ApiException(ApiErrorKind.Timeout, "server 응답 시간이 초과되었습니다.");
                }
                catch (Exception e) when (e is HttpRequestException or IOException)
                {
                    throw new ApiException(ApiErrorKind.Network, "server와의 연결이 끊어졌습니다.", inner: e);
                }

                var advice = AdviceEvent.FromSse(sse);
                if (advice is null)
                {
                    continue;
                }
                yield return advice;
                if (advice is AdviceEvent.Done or AdviceEvent.Error)
                {
                    yield break;
                }
            }
            // done이나 error 없이 끝났다.
            throw new ApiException(ApiErrorKind.Protocol, "답변이 중간에 끊어졌습니다.");
        }
        finally
        {
            await events.DisposeAsync().ConfigureAwait(false);
            await stream.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>응답 header까지 받는다. SSE가 아니면 JSON 오류로 읽어 예외를 던진다.</summary>
    private async Task<HttpResponseMessage> OpenStreamAsync(
        HttpRequestMessage request, CancellationToken linkedToken, CancellationToken callerToken)
    {
        HttpResponseMessage? response = null;
        try
        {
            response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linkedToken).ConfigureAwait(false);
            var mediaType = response.Content.Headers.ContentType?.MediaType;
            if (response.IsSuccessStatusCode && string.Equals(mediaType, "text/event-stream", StringComparison.OrdinalIgnoreCase))
            {
                var opened = response;
                response = null;
                return opened;
            }
            var text = await response.Content.ReadAsStringAsync(linkedToken).ConfigureAwait(false);
            var envelope = ParseEnvelope<JsonElement>(text);
            if (response.IsSuccessStatusCode && envelope is not { Success: false })
            {
                throw new ApiException(ApiErrorKind.Protocol, "server 응답을 읽지 못했습니다.", response.StatusCode);
            }
            throw ErrorFor(response.StatusCode, envelope?.Message, authorized: true);
        }
        catch (OperationCanceledException) when (!callerToken.IsCancellationRequested)
        {
            throw new ApiException(ApiErrorKind.Timeout, "server 응답 시간이 초과되었습니다.");
        }
        catch (Exception e) when (e is HttpRequestException or IOException)
        {
            throw NetworkError(e);
        }
        finally
        {
            response?.Dispose();
        }
    }

    private static ApiEnvelope<T>? ParseEnvelope<T>(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }
        try
        {
            return JsonSerializer.Deserialize<ApiEnvelope<T>>(text, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private ApiException ErrorFor(HttpStatusCode status, string? serverMessage, bool authorized)
    {
        var message = string.IsNullOrWhiteSpace(serverMessage) ? null : serverMessage.Trim();
        if (status == HttpStatusCode.Unauthorized)
        {
            if (!authorized)
            {
                return new ApiException(ApiErrorKind.Unauthorized, message ?? "로그인에 실패했습니다.", status);
            }
            _token = null;
            return new ApiException(ApiErrorKind.Unauthorized, "로그인이 만료되었습니다. 다시 로그인해 주세요.", status);
        }
        if (message is null)
        {
            var code = (int)status;
            message = status == HttpStatusCode.TooManyRequests
                ? "오늘 사용량 상한에 도달했습니다."
                : code is >= 200 and < 300
                    ? "server 응답을 읽지 못했습니다."
                    : $"server 오류가 발생했습니다. (HTTP {code})";
        }
        return new ApiException(ApiErrorKind.Http, message, status);
    }

    private static ApiException NetworkError(Exception e)
    {
        var message = e.InnerException is AuthenticationException
            ? "SSL 인증서를 확인하지 못했습니다."
            : "server에 연결하지 못했습니다.";
        return new ApiException(ApiErrorKind.Network, message, inner: e);
    }
}
