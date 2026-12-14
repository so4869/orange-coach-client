namespace OrangeCoach.Core.Settings;

/// <summary>disk에 저장하는 설정. 비밀번호와 token은 여기에 넣지 않는다.</summary>
public sealed class AppSettings
{
    public string ServerUrl { get; set; } = "";
    public bool IgnoreCertificateErrors { get; set; }
    public string Username { get; set; } = "";
    /// <summary>캡처할 모니터 순번. null이면 주 모니터를 쓴다.</summary>
    public int? MonitorIndex { get; set; }

    /// <summary>잘못된 값을 기본값으로 되돌린 사본을 만든다.</summary>
    public AppSettings Sanitized() => new()
    {
        ServerUrl = Settings.ServerUrl.NormalizeOrEmpty(ServerUrl),
        IgnoreCertificateErrors = IgnoreCertificateErrors,
        Username = (Username ?? "").Trim(),
        MonitorIndex = MonitorIndex is >= 0 ? MonitorIndex : null,
    };
}
