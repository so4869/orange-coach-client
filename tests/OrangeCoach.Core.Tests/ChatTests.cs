using System.Text.Json.Nodes;
using OrangeCoach.Core.Chat;
using OrangeCoach.Core.Live;

namespace OrangeCoach.Core.Tests;

public class ChatRulesTests
{
    [Theory]
    [InlineData("질문", "질문")]
    [InlineData("  질문  ", "질문")]
    [InlineData("첫 줄\r\n둘째 줄\r\n", "첫 줄\n둘째 줄")]
    [InlineData("a\rb", "a\nb")]
    public void Normalizes_question(string input, string expected)
    {
        Assert.True(ChatRules.TryNormalizeQuestion(input, out var question, out var error));
        Assert.Equal(expected, question);
        Assert.Equal("", error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \r\n\t ")]
    public void Blank_question_is_rejected(string? input)
    {
        Assert.False(ChatRules.TryNormalizeQuestion(input, out _, out var error));
        Assert.Equal("질문을 입력해 주세요.", error);
    }

    [Fact]
    public void Length_limit_is_2000_after_normalizing()
    {
        Assert.Equal(2000, ChatRules.MaxQuestionLength);
        Assert.True(ChatRules.TryNormalizeQuestion(new string('a', 2000), out _, out _));
        Assert.True(ChatRules.TryNormalizeQuestion("  " + new string('a', 2000) + "\r\n", out _, out _));
        // "\r\n" 1000개는 "\n" 1000개로 세므로 2000자 안에 들어간다.
        Assert.True(ChatRules.TryNormalizeQuestion("a" + string.Concat(Enumerable.Repeat("\r\n", 1000)) + "b", out var q, out _));
        Assert.Equal(1002, q.Length);

        Assert.False(ChatRules.TryNormalizeQuestion(new string('a', 2001), out _, out var error));
        Assert.Contains("2000", error);
        Assert.Contains("2001", error);
    }
}

public class ChatDraftTests
{
    private static Func<CancellationToken, Task<LiveDataResult>> Probe(LiveDataStatus status, JsonObject? data = null) =>
        _ => Task.FromResult(new LiveDataResult(status, data));

    private static JsonObject LoadSample() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Samples", "allgamedata.json")))!.AsObject();

    [Fact]
    public void Starts_empty()
    {
        var draft = new ChatDraft();
        Assert.False(draft.HasImage);
        Assert.False(draft.HasLiveData);
    }

    [Fact]
    public async Task Screen_is_attached_when_no_game_is_running()
    {
        var draft = new ChatDraft();

        var result = await draft.AttachScreenAsync(Probe(LiveDataStatus.NotRunning), _ => Task.FromResult<byte[]>([1, 2, 3]));

        Assert.Equal(ScreenAttachResult.Attached, result);
        Assert.Equal(new byte[] { 1, 2, 3 }, draft.Image!.Jpeg);
        Assert.Equal(DraftImageSource.Capture, draft.Image.Source);
        Assert.False(draft.HasPastedImage);
    }

    [Theory]
    [InlineData(LiveDataStatus.Ok)]
    [InlineData(LiveDataStatus.NotReady)]
    public async Task Screen_capture_is_refused_while_a_game_is_running(LiveDataStatus status)
    {
        var draft = new ChatDraft();
        var captured = false;

        var result = await draft.AttachScreenAsync(Probe(status), _ =>
        {
            captured = true;
            return Task.FromResult<byte[]>([9]);
        });

        Assert.Equal(ScreenAttachResult.GameRunning, result);
        Assert.False(captured);
        Assert.False(draft.HasImage);
    }

    [Fact]
    public async Task Refusal_keeps_a_screen_attached_before_the_game()
    {
        var draft = new ChatDraft();
        await draft.AttachScreenAsync(Probe(LiveDataStatus.NotRunning), _ => Task.FromResult<byte[]>([1]));

        var result = await draft.AttachScreenAsync(Probe(LiveDataStatus.Ok), _ => Task.FromResult<byte[]>([2]));

        Assert.Equal(ScreenAttachResult.GameRunning, result);
        Assert.Equal(new byte[] { 1 }, draft.Image!.Jpeg);
    }

    [Fact]
    public async Task Cancelled_screen_attach_captures_nothing()
    {
        var draft = new ChatDraft();
        using var cts = new CancellationTokenSource();
        var captured = false;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => draft.AttachScreenAsync(
            _ =>
            {
                cts.Cancel();
                return Task.FromResult(new LiveDataResult(LiveDataStatus.NotRunning, null));
            },
            _ =>
            {
                captured = true;
                return Task.FromResult<byte[]>([1]);
            },
            cts.Token));

        Assert.False(captured);
        Assert.False(draft.HasImage);
    }

    [Fact]
    public async Task Live_data_is_sanitised_before_it_is_attached()
    {
        var draft = new ChatDraft();
        var sample = LoadSample();

        var status = await draft.AttachLiveDataAsync(Probe(LiveDataStatus.Ok, sample));

        Assert.Equal(LiveDataStatus.Ok, status);
        Assert.True(JsonNode.DeepEquals(LiveDataSanitizer.Sanitize(sample), draft.LiveData));
        var json = draft.LiveData!.ToJsonString();
        Assert.All(new[] { "OrangeMe", "AllyFox", "EnemyKing", "riotId", "summonerName", "KillerName" },
            name => Assert.DoesNotContain(name, json));
        Assert.True(draft.LiveData["allPlayers"]![0]!["isMe"]!.GetValue<bool>());
    }

    [Theory]
    [InlineData(LiveDataStatus.NotRunning)]
    [InlineData(LiveDataStatus.NotReady)]
    public async Task Live_data_is_not_attached_without_a_readable_game(LiveDataStatus status)
    {
        var draft = new ChatDraft();

        Assert.Equal(status, await draft.AttachLiveDataAsync(Probe(status)));
        Assert.False(draft.HasLiveData);
    }

    [Fact]
    public async Task Ok_without_data_counts_as_not_ready()
    {
        var draft = new ChatDraft();

        Assert.Equal(LiveDataStatus.NotReady, await draft.AttachLiveDataAsync(Probe(LiveDataStatus.Ok)));
        Assert.False(draft.HasLiveData);
    }

    [Fact]
    public async Task Attachments_can_be_removed_one_by_one_or_together()
    {
        var draft = new ChatDraft();
        await draft.AttachScreenAsync(Probe(LiveDataStatus.NotRunning), _ => Task.FromResult<byte[]>([1]));
        await draft.AttachLiveDataAsync(Probe(LiveDataStatus.Ok, LoadSample()));
        Assert.True(draft.HasImage && draft.HasLiveData);

        draft.RemoveImage();
        Assert.False(draft.HasImage);
        Assert.True(draft.HasLiveData);

        draft.RemoveLiveData();
        Assert.False(draft.HasLiveData);

        await draft.AttachScreenAsync(Probe(LiveDataStatus.NotRunning), _ => Task.FromResult<byte[]>([1]));
        await draft.AttachLiveDataAsync(Probe(LiveDataStatus.Ok, LoadSample()));
        draft.Clear();
        Assert.False(draft.HasImage || draft.HasLiveData);
    }

    // ---- 붙여 넣은 이미지 ----

    private static Func<CancellationToken, Task<LiveDataResult>> ProbeMustNotRun(Action onCall) => _ =>
    {
        onCall();
        return Task.FromResult(new LiveDataResult(LiveDataStatus.Ok, null));
    };

    [Fact]
    public void Pasted_image_is_attached_without_any_gate()
    {
        // 붙여 넣기에는 probe도 capture도 받지 않는다. 게임 실행 여부와 상관없이 첨부된다.
        var draft = new ChatDraft();

        draft.AttachPastedImage([7, 8]);

        Assert.True(draft.HasImage);
        Assert.True(draft.HasPastedImage);
        Assert.Equal(new byte[] { 7, 8 }, draft.Image!.Jpeg);
        Assert.Equal(DraftImageSource.Pasted, draft.Image.Source);
    }

    [Fact]
    public async Task Pasting_replaces_the_attached_image_and_only_one_is_kept()
    {
        var draft = new ChatDraft();
        await draft.AttachScreenAsync(Probe(LiveDataStatus.NotRunning), _ => Task.FromResult<byte[]>([1]));

        draft.AttachPastedImage([2]);
        Assert.Equal(new byte[] { 2 }, draft.Image!.Jpeg);
        Assert.True(draft.HasPastedImage);

        draft.AttachPastedImage([3]);
        Assert.Equal(new byte[] { 3 }, draft.Image!.Jpeg);

        await draft.AttachScreenAsync(Probe(LiveDataStatus.NotRunning), _ => Task.FromResult<byte[]>([4]));
        Assert.Equal(new byte[] { 4 }, draft.Image!.Jpeg);
        Assert.False(draft.HasPastedImage);
    }

    [Fact]
    public async Task Tool_capture_is_still_refused_during_a_game_and_keeps_the_pasted_image()
    {
        var draft = new ChatDraft();
        draft.AttachPastedImage([2]);
        var captured = false;

        var result = await draft.AttachScreenAsync(Probe(LiveDataStatus.Ok), _ =>
        {
            captured = true;
            return Task.FromResult<byte[]>([9]);
        });

        Assert.Equal(ScreenAttachResult.GameRunning, result);
        Assert.False(captured);
        Assert.Equal(new byte[] { 2 }, draft.Image!.Jpeg);
        Assert.True(draft.HasPastedImage);
    }

    [Fact]
    public async Task Champ_select_uses_the_pasted_image_without_probe_or_capture()
    {
        var draft = new ChatDraft();
        draft.AttachPastedImage([5, 6]);
        var probed = false;
        var captured = false;

        var image = await draft.ImageForChampSelectAsync(
            ProbeMustNotRun(() => probed = true),
            _ =>
            {
                captured = true;
                return Task.FromResult<byte[]>([9]);
            });

        Assert.Equal(new byte[] { 5, 6 }, image.Jpeg);
        Assert.Same(draft.Image, image.Pasted);
        Assert.False(probed);
        Assert.False(captured);
    }

    [Fact]
    public async Task Champ_select_captures_through_the_gate_when_nothing_is_pasted()
    {
        var draft = new ChatDraft();

        var image = await draft.ImageForChampSelectAsync(Probe(LiveDataStatus.NotRunning), _ => Task.FromResult<byte[]>([1, 2]));

        Assert.Equal(new byte[] { 1, 2 }, image.Jpeg);
        Assert.Null(image.Pasted);
        Assert.False(draft.HasImage); // 챔피언 선택용 캡처는 첨부로 남기지 않는다
    }

    [Fact]
    public async Task Champ_select_ignores_a_tool_capture_attachment_and_captures_again()
    {
        var draft = new ChatDraft();
        await draft.AttachScreenAsync(Probe(LiveDataStatus.NotRunning), _ => Task.FromResult<byte[]>([1]));

        var image = await draft.ImageForChampSelectAsync(Probe(LiveDataStatus.NotRunning), _ => Task.FromResult<byte[]>([2]));

        Assert.Equal(new byte[] { 2 }, image.Jpeg);
        Assert.Null(image.Pasted);
        Assert.Equal(new byte[] { 1 }, draft.Image!.Jpeg);
    }

    [Theory]
    [InlineData(LiveDataStatus.Ok)]
    [InlineData(LiveDataStatus.NotReady)]
    public async Task Champ_select_without_pasted_image_is_refused_during_a_game(LiveDataStatus status)
    {
        var draft = new ChatDraft();
        var captured = false;

        var image = await draft.ImageForChampSelectAsync(Probe(status), _ =>
        {
            captured = true;
            return Task.FromResult<byte[]>([9]);
        });

        Assert.Null(image.Jpeg);
        Assert.Null(image.Pasted);
        Assert.False(captured);
    }

    [Fact]
    public async Task Sent_attachments_are_cleared_on_done()
    {
        var draft = new ChatDraft();
        draft.AttachPastedImage([1]);
        await draft.AttachLiveDataAsync(Probe(LiveDataStatus.Ok, LoadSample()));
        var sentImage = draft.Image;
        var sentLiveData = draft.LiveData;

        draft.MarkSent(sentImage, sentLiveData);

        Assert.False(draft.HasImage);
        Assert.False(draft.HasLiveData);
    }

    [Fact]
    public async Task Champ_select_done_clears_only_the_pasted_image_it_used()
    {
        var draft = new ChatDraft();
        draft.AttachPastedImage([1]);
        await draft.AttachLiveDataAsync(Probe(LiveDataStatus.Ok, LoadSample()));
        var image = await draft.ImageForChampSelectAsync(Probe(LiveDataStatus.Ok), _ => Task.FromResult<byte[]>([9]));

        draft.MarkSent(image.Pasted, null);

        Assert.False(draft.HasImage);
        Assert.True(draft.HasLiveData);
    }

    [Fact]
    public void Image_pasted_while_the_answer_was_streaming_survives_done()
    {
        var draft = new ChatDraft();
        draft.AttachPastedImage([1]);
        var sentImage = draft.Image;

        draft.AttachPastedImage([2]); // 답변을 받는 동안 다음 질문용으로 붙여 넣음
        draft.MarkSent(sentImage, null);

        Assert.Equal(new byte[] { 2 }, draft.Image!.Jpeg);
    }

    [Fact]
    public void Mark_sent_with_nothing_sent_changes_nothing()
    {
        var draft = new ChatDraft();
        draft.AttachPastedImage([1]);

        draft.MarkSent(null, null);

        Assert.True(draft.HasImage);
    }
}

public class PasteRulesTests
{
    private static readonly string[] OnePng = [@"C:\Users\me\Pictures\shot.png"];

    [Fact]
    public void Image_only_is_attached()
    {
        Assert.Equal(PasteAction.AttachImage, PasteRules.Decide(hasText: false, hasImage: true, files: null));
    }

    [Fact]
    public void Text_is_pasted_as_usual()
    {
        Assert.Equal(PasteAction.PasteText, PasteRules.Decide(hasText: true, hasImage: false, files: null));
    }

    [Fact]
    public void Text_wins_when_both_text_and_image_are_present()
    {
        Assert.Equal(PasteAction.PasteText, PasteRules.Decide(hasText: true, hasImage: true, files: null));
        Assert.Equal(PasteAction.PasteText, PasteRules.Decide(hasText: true, hasImage: false, files: OnePng));
    }

    [Fact]
    public void Empty_clipboard_falls_back_to_the_default_paste()
    {
        Assert.Equal(PasteAction.PasteText, PasteRules.Decide(false, false, null));
        Assert.Equal(PasteAction.PasteText, PasteRules.Decide(false, false, []));
    }

    [Fact]
    public void Bitmap_is_preferred_over_a_file()
    {
        Assert.Equal(PasteAction.AttachImage, PasteRules.Decide(false, true, OnePng));
    }

    [Theory]
    [InlineData("shot.png")]
    [InlineData("shot.jpg")]
    [InlineData("shot.jpeg")]
    [InlineData("SHOT.PNG")]
    [InlineData("/home/me/a.b/shot.JpEg")]
    public void Single_image_file_is_attached(string path)
    {
        Assert.Equal(PasteAction.AttachImageFile, PasteRules.Decide(false, false, [path]));
        Assert.Equal(path, PasteRules.SingleImageFile([path]));
    }

    [Theory]
    [InlineData("shot.gif")]
    [InlineData("shot.bmp")]
    [InlineData("shot.png.txt")]
    [InlineData("png")]
    [InlineData("")]
    public void Other_files_are_not_attached(string path)
    {
        Assert.Equal(PasteAction.PasteText, PasteRules.Decide(false, false, [path]));
        Assert.Null(PasteRules.SingleImageFile([path]));
    }

    [Fact]
    public void More_than_one_file_is_not_attached()
    {
        Assert.Equal(PasteAction.PasteText, PasteRules.Decide(false, false, ["a.png", "b.png"]));
        Assert.Null(PasteRules.SingleImageFile(["a.png", "b.png"]));
        Assert.Null(PasteRules.SingleImageFile(null));
    }
}
