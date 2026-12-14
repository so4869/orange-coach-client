namespace OrangeCoach.Core.Settings;

/// <summary>server URL 검증. https만 받는다.</summary>
public static class ServerUrl
{
    public static bool TryNormalize(string? input, out Uri? baseUri, out string error)
    {
        baseUri = null;
        error = "";
        var text = (input ?? "").Trim();
        if (text.Length == 0)
        {
            error = "server URL을 입력해 주세요.";
            return false;
        }
        if (!text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            error = "server URL은 https:// 로 시작해야 합니다.";
            return false;
        }
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(uri.Host))
        {
            error = "server URL 형식이 올바르지 않습니다.";
            return false;
        }
        if (uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0)
        {
            error = "server URL에는 주소만 입력해 주세요.";
            return false;
        }
        // 끝의 '/'를 없애 두면 뒤에 /api/... 를 그대로 붙일 수 있다.
        baseUri = new Uri(uri.GetLeftPart(UriPartial.Path).TrimEnd('/'));
        return true;
    }

    /// <summary>검증을 통과하면 정리된 문자열을, 아니면 빈 문자열을 돌려준다.</summary>
    public static string NormalizeOrEmpty(string? input) =>
        TryNormalize(input, out var uri, out _) ? ToText(uri!) : "";

    public static string ToText(Uri baseUri) => baseUri.AbsoluteUri.TrimEnd('/');
}
