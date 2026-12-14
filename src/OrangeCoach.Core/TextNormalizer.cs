namespace OrangeCoach.Core;

public static class TextNormalizer
{
    /// <summary>Windows TextBox는 "\r\n"만 줄바꿈으로 그린다. 조각 단위로 불러도 결과가 같도록 '\r'은 모두 버린다.</summary>
    public static string ToWindowsNewlines(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return "";
        }
        return text.Replace("\r", "").Replace("\n", "\r\n");
    }
}
