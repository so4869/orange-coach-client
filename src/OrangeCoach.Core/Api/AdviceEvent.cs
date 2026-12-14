using System.Text.Json;

namespace OrangeCoach.Core.Api;

/// <summary>추천 stream에서 오는 event</summary>
public abstract record AdviceEvent
{
    /// <summary>진행 상황 한 줄</summary>
    public sealed record Status(string Message) : AdviceEvent;

    /// <summary>답변 조각</summary>
    public sealed record Delta(string Text) : AdviceEvent;

    /// <summary>끝. 오늘 사용량이 함께 온다.</summary>
    public sealed record Done(int Used, int Limit) : AdviceEvent;

    public sealed record Error(string Message) : AdviceEvent;

    /// <summary>모르는 event 이름이면 null을 돌려준다. data가 약속과 다르면 ApiException을 던진다.</summary>
    public static AdviceEvent? FromSse(SseEvent sse)
    {
        try
        {
            switch (sse.Event)
            {
                case "status":
                    return new Status(ReadString(sse.Data, "message"));
                case "delta":
                    return new Delta(ReadString(sse.Data, "text"));
                case "error":
                    return new Error(ReadString(sse.Data, "message"));
                case "done":
                {
                    using var doc = JsonDocument.Parse(sse.Data);
                    var root = doc.RootElement;
                    return new Done(root.GetProperty("used").GetInt32(), root.GetProperty("limit").GetInt32());
                }
                default:
                    return null;
            }
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new ApiException(ApiErrorKind.Protocol, "server 응답을 읽지 못했습니다.", inner: e);
        }
    }

    private static string ReadString(string json, string property)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty(property).GetString() ?? "";
    }
}
