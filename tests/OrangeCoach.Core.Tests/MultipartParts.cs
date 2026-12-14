using System.Text;

namespace OrangeCoach.Core.Tests;

internal sealed record MultipartPart(string Name, string? FileName, string? ContentType, byte[] Body)
{
    public string Text => Encoding.UTF8.GetString(Body);
}

/// <summary>보낸 multipart 본문을 part별로 나눠 확인하기 위한 도구</summary>
internal static class MultipartParts
{
    public static List<MultipartPart> Parse(RecordedRequest request)
    {
        var contentType = request.ContentType ?? throw new InvalidOperationException("Content-Type이 없습니다.");
        const string marker = "boundary=";
        var boundary = contentType[(contentType.IndexOf(marker, StringComparison.Ordinal) + marker.Length)..].Trim('"');
        // Latin1은 byte와 글자가 1:1이라 위치를 그대로 쓸 수 있다.
        var text = Encoding.Latin1.GetString(request.Body ?? []);
        var delimiter = "--" + boundary;

        var parts = new List<MultipartPart>();
        var sections = text.Split(delimiter);
        // 첫 조각은 비어 있고 마지막 조각은 "--\r\n"이다.
        for (var i = 1; i < sections.Length - 1; i++)
        {
            var section = sections[i];
            var headerEnd = section.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            var headers = section[..headerEnd].Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            var body = section[(headerEnd + 4)..^2]; // 끝의 "\r\n" 제외

            var disposition = headers.Single(h => h.StartsWith("Content-Disposition:", StringComparison.OrdinalIgnoreCase));
            var type = headers.SingleOrDefault(h => h.StartsWith("Content-Type:", StringComparison.OrdinalIgnoreCase));
            parts.Add(new MultipartPart(
                Quoted(disposition, " name=") ?? throw new InvalidOperationException("name이 없습니다."),
                Quoted(disposition, " filename="),
                type?["Content-Type:".Length..].Trim(),
                Encoding.Latin1.GetBytes(body)));
        }
        Assert.Equal("--\r\n", sections[^1]);
        return parts;
    }

    private static string? Quoted(string header, string key)
    {
        var start = header.IndexOf(key + "\"", StringComparison.Ordinal);
        if (start < 0)
        {
            return null;
        }
        start += key.Length + 1;
        return header[start..header.IndexOf('"', start)];
    }
}
