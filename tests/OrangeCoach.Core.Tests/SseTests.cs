using System.Text;
using OrangeCoach.Core.Api;

namespace OrangeCoach.Core.Tests;

public class SseParserTests
{
    private static async Task<List<SseEvent>> ParseAsync(string text)
    {
        var events = new List<SseEvent>();
        await foreach (var e in SseParser.ReadAsync(new MemoryStream(Encoding.UTF8.GetBytes(text))))
        {
            events.Add(e);
        }
        return events;
    }

    [Fact]
    public async Task Reads_events_in_order()
    {
        var events = await ParseAsync(
            "event: status\ndata: {\"message\":\"분석 중\"}\n\n" +
            "event: delta\ndata: {\"text\":\"안녕\"}\n\n" +
            "event: done\ndata: {\"used\":3,\"limit\":1000}\n\n");

        Assert.Equal(
            [
                new SseEvent("status", "{\"message\":\"분석 중\"}"),
                new SseEvent("delta", "{\"text\":\"안녕\"}"),
                new SseEvent("done", "{\"used\":3,\"limit\":1000}"),
            ],
            events);
    }

    [Fact]
    public async Task Handles_crlf_comments_and_missing_space()
    {
        var events = await ParseAsync(": keep-alive\r\nevent:delta\r\ndata:{\"text\":\"a\"}\r\n\r\n");
        Assert.Equal([new SseEvent("delta", "{\"text\":\"a\"}")], events);
    }

    [Fact]
    public async Task Joins_multiple_data_lines_and_defaults_event_name()
    {
        var events = await ParseAsync("data: one\ndata: two\n\n");
        Assert.Equal([new SseEvent("message", "one\ntwo")], events);
    }

    [Fact]
    public async Task Ignores_unknown_fields_and_blank_runs()
    {
        var events = await ParseAsync("\n\nid: 7\nretry: 100\nevent: delta\ndata: x\n\n\n\n");
        Assert.Equal([new SseEvent("delta", "x")], events);
    }

    [Fact]
    public async Task Drops_event_cut_off_before_blank_line()
    {
        var events = await ParseAsync("event: delta\ndata: {\"text\":\"a\"}\n\nevent: delta\ndata: {\"text\":\"b");
        Assert.Single(events);
    }

    [Fact]
    public async Task Keeps_only_one_leading_space_removed()
    {
        var events = await ParseAsync("event: delta\ndata:  two spaces\n\n");
        Assert.Equal(" two spaces", events[0].Data);
    }
}

public class AdviceEventTests
{
    [Fact]
    public void Maps_known_events()
    {
        Assert.Equal(new AdviceEvent.Status("전적 확인 중"), AdviceEvent.FromSse(new SseEvent("status", "{\"message\":\"전적 확인 중\"}")));
        Assert.Equal(new AdviceEvent.Delta("줄1\n줄2"), AdviceEvent.FromSse(new SseEvent("delta", "{\"text\":\"줄1\\n줄2\"}")));
        Assert.Equal(new AdviceEvent.Done(12, 1000), AdviceEvent.FromSse(new SseEvent("done", "{\"used\":12,\"limit\":1000}")));
        Assert.Equal(new AdviceEvent.Error("실패"), AdviceEvent.FromSse(new SseEvent("error", "{\"message\":\"실패\"}")));
    }

    [Fact]
    public void Unknown_event_is_ignored()
    {
        Assert.Null(AdviceEvent.FromSse(new SseEvent("ping", "{}")));
    }

    [Theory]
    [InlineData("delta", "not json")]
    [InlineData("delta", "{\"other\":1}")]
    [InlineData("done", "{\"used\":\"x\"}")]
    [InlineData("status", "[]")]
    public void Malformed_data_is_a_protocol_error(string name, string data)
    {
        var e = Assert.Throws<ApiException>(() => AdviceEvent.FromSse(new SseEvent(name, data)));
        Assert.Equal(ApiErrorKind.Protocol, e.Kind);
    }
}
