using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OrangeCoach.Core.Live;

public enum LiveDataStatus
{
    /// <summary>연결 거부나 timeout. 게임이 돌고 있지 않다.</summary>
    NotRunning,
    /// <summary>응답은 왔지만 게임 정보를 아직 읽을 수 없다. (loading 화면 등)</summary>
    NotReady,
    Ok,
}

public sealed record LiveDataResult(LiveDataStatus Status, JsonObject? Data)
{
    /// <summary>무엇이든 응답이 오면 게임이 돌고 있는 것으로 본다.</summary>
    public bool GameRunning => Status != LiveDataStatus.NotRunning;
}

/// <summary>라이엇 공식 local API(Live Client Data) 조회. 사용자가 버튼을 눌렀을 때만 부른다.</summary>
public sealed class LiveDataClient : IDisposable
{
    public static readonly Uri AllGameDataUri = new("https://127.0.0.1:2999/liveclientdata/allgamedata");
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    private readonly HttpClient _http;
    private readonly Uri _uri;

    public LiveDataClient() : this(CreateLoopbackHandler())
    {
    }

    /// <summary>테스트용. 실제 실행에서는 항상 AllGameDataUri만 조회한다.</summary>
    internal LiveDataClient(HttpMessageHandler handler, Uri? uri = null)
    {
        _uri = uri ?? AllGameDataUri;
        if (!_uri.IsLoopback)
        {
            throw new ArgumentException("loopback 주소만 조회할 수 있습니다.", nameof(uri));
        }
        _http = new HttpClient(handler, disposeHandler: true)
        {
            Timeout = Timeout,
            MaxResponseContentBufferSize = 8 * 1024 * 1024,
        };
    }

    /// <summary>
    /// 게임이 쓰는 자체 서명 인증서를 받기 위한 handler.
    /// 이 handler는 127.0.0.1:2999 조회에만 쓰고 server 호출에는 쓰지 않는다.
    /// </summary>
    internal static SocketsHttpHandler CreateLoopbackHandler()
    {
        var handler = new SocketsHttpHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            ConnectTimeout = Timeout,
        };
        handler.SslOptions.RemoteCertificateValidationCallback = (_, _, _, _) => true;
        return handler;
    }

    public async Task<LiveDataResult> FetchAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await _http.GetAsync(_uri, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                return new LiveDataResult(LiveDataStatus.NotReady, null);
            }
            var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return JsonNode.Parse(text) is JsonObject data
                ? new LiveDataResult(LiveDataStatus.Ok, data)
                : new LiveDataResult(LiveDataStatus.NotReady, null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new LiveDataResult(LiveDataStatus.NotRunning, null); // timeout
        }
        catch (HttpRequestException e) when (e.HttpRequestError is HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError)
        {
            return new LiveDataResult(LiveDataStatus.NotRunning, null);
        }
        catch (Exception e) when (e is HttpRequestException or IOException or JsonException)
        {
            // 2999 port에서 무언가 응답했다. 캡처를 막는 쪽으로 판단한다.
            return new LiveDataResult(LiveDataStatus.NotReady, null);
        }
    }

    public void Dispose() => _http.Dispose();
}
