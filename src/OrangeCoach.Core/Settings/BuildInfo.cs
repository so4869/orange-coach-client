using System.Reflection;

namespace OrangeCoach.Core.Settings;

/// <summary>build할 때 넣은 값을 읽는다.</summary>
public static class BuildInfo
{
    public const string DefaultServerUrlKey = "DefaultServerUrl";

    /// <summary>MSBuild 속성 DefaultServerUrl로 넣은 기본 server URL. 없거나 https가 아니면 빈 문자열이다.</summary>
    public static string DefaultServerUrl(Assembly assembly)
    {
        var value = assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == DefaultServerUrlKey)?.Value;
        return ServerUrl.NormalizeOrEmpty(value);
    }
}
