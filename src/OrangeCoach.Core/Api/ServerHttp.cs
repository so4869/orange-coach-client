namespace OrangeCoach.Core.Api;

public static class ServerHttp
{
    /// <summary>server용 HttpClient. 인증서 검증 무시는 사용자가 옵션을 켰을 때만 적용한다.</summary>
    public static HttpClient Create(bool ignoreCertificateErrors)
    {
        var handler = new SocketsHttpHandler
        {
            // 다른 주소로 token이 따라가지 않도록 redirect는 따르지 않는다.
            AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(15),
        };
        if (ignoreCertificateErrors)
        {
            handler.SslOptions.RemoteCertificateValidationCallback = (_, _, _, _) => true;
        }
        // 답변 stream은 2분까지 걸리므로 전체 timeout은 두지 않고 호출마다 따로 건다.
        return new HttpClient(handler, disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };
    }
}
