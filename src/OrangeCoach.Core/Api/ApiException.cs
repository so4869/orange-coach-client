using System.Net;

namespace OrangeCoach.Core.Api;

public enum ApiErrorKind
{
    /// <summary>401. token을 버리고 로그인 화면으로 돌아가야 한다.</summary>
    Unauthorized,
    /// <summary>그 밖의 2xx가 아닌 응답이나 success=false</summary>
    Http,
    /// <summary>연결 실패, 인증서 오류</summary>
    Network,
    Timeout,
    /// <summary>약속과 다른 응답</summary>
    Protocol,
}

public sealed class ApiException : Exception
{
    public ApiErrorKind Kind { get; }
    public HttpStatusCode? StatusCode { get; }

    public ApiException(ApiErrorKind kind, string message, HttpStatusCode? statusCode = null, Exception? inner = null)
        : base(message, inner)
    {
        Kind = kind;
        StatusCode = statusCode;
    }
}
