using System.Runtime.CompilerServices;
using System.Text;

namespace OrangeCoach.Core.Api;

public readonly record struct SseEvent(string Event, string Data);

/// <summary>text/event-stream을 event 단위로 읽는다.</summary>
public static class SseParser
{
    public static async IAsyncEnumerable<SseEvent> ReadAsync(
        Stream stream,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: true);
        string? eventName = null;
        StringBuilder? data = null;

        while (true)
        {
            var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            if (line is null)
            {
                // 빈 줄로 끝나지 않은 마지막 event는 잘린 것이므로 버린다.
                yield break;
            }
            if (line.Length == 0)
            {
                if (data is not null)
                {
                    yield return new SseEvent(string.IsNullOrEmpty(eventName) ? "message" : eventName, data.ToString());
                }
                eventName = null;
                data = null;
                continue;
            }
            if (line[0] == ':')
            {
                continue; // 주석 (연결 유지용)
            }

            var colon = line.IndexOf(':');
            var field = colon < 0 ? line : line[..colon];
            var value = colon < 0 ? "" : line[(colon + 1)..];
            if (value.StartsWith(' '))
            {
                value = value[1..];
            }

            switch (field)
            {
                case "event":
                    eventName = value;
                    break;
                case "data":
                    if (data is null)
                    {
                        data = new StringBuilder(value);
                    }
                    else
                    {
                        data.Append('\n').Append(value);
                    }
                    break;
            }
        }
    }
}
