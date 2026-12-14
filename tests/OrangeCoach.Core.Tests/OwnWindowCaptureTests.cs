using OrangeCoach.Core.Capture;
using OrangeCoach.Core.Chat;
using OrangeCoach.Core.Live;

namespace OrangeCoach.Core.Tests;

public class ScreenRectTests
{
    private static readonly ScreenRect Monitor1 = new(0, 0, 1920, 1080);
    private static readonly ScreenRect Monitor2 = new(1920, 0, 1920, 1080);
    private static readonly ScreenRect MonitorLeft = new(-1920, 0, 1920, 1080);

    [Theory]
    [InlineData(100, 100, 960, 720, true)]     // 모니터 안
    [InlineData(1500, 200, 960, 720, true)]    // 두 모니터에 걸침
    [InlineData(-500, -300, 960, 720, true)]   // 모서리만 걸침
    [InlineData(1920, 0, 960, 720, false)]     // 옆 모니터에 딱 붙음
    [InlineData(2000, 100, 960, 720, false)]   // 옆 모니터 안
    [InlineData(0, 1080, 960, 720, false)]     // 아래에 딱 붙음
    [InlineData(-960, 0, 960, 720, false)]     // 왼쪽에 딱 붙음
    [InlineData(1919, 0, 960, 720, true)]      // 1px 겹침
    public void Intersection_with_the_first_monitor(int x, int y, int width, int height, bool expected)
    {
        var window = new ScreenRect(x, y, width, height);
        Assert.Equal(expected, window.Intersects(Monitor1));
        Assert.Equal(expected, Monitor1.Intersects(window));
    }

    [Fact]
    public void Works_with_monitors_at_negative_coordinates()
    {
        Assert.True(new ScreenRect(-1000, 100, 500, 500).Intersects(MonitorLeft));
        Assert.False(new ScreenRect(-1000, 100, 500, 500).Intersects(Monitor1));
        Assert.False(Monitor1.Intersects(Monitor2));
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(100, 0)]
    [InlineData(-5, 100)]
    public void Empty_rectangles_never_intersect(int width, int height)
    {
        Assert.True(new ScreenRect(10, 10, width, height).IsEmpty);
        Assert.False(new ScreenRect(10, 10, width, height).Intersects(Monitor1));
    }

    [Fact]
    public void Side_borders_are_removed_from_left_right_and_bottom_only()
    {
        Assert.Equal(new ScreenRect(108, 50, 784, 592), new ScreenRect(100, 50, 800, 600).WithoutSideBorders(8));
        Assert.Equal(new ScreenRect(100, 50, 800, 600), new ScreenRect(100, 50, 800, 600).WithoutSideBorders(0));
    }

    [Fact]
    public void Window_snapped_to_the_edge_of_the_other_monitor_does_not_count_as_overlapping()
    {
        // 창 영역은 보이지 않는 테두리 때문에 옆 모니터로 8px 넘어가 있다.
        var raw = new ScreenRect(1912, 0, 976, 1048);
        Assert.True(raw.Intersects(Monitor1));
        Assert.False(raw.WithoutSideBorders(8).Intersects(Monitor1));
        Assert.True(raw.WithoutSideBorders(8).Intersects(Monitor2));
    }
}

public class OwnWindowCaptureTests
{
    private static readonly ScreenRect Monitor = new(0, 0, 1920, 1080);

    /// <summary>부른 순서를 적어 두는 가짜 창</summary>
    private sealed class FakeWindow(ScreenRect? bounds) : IOwnWindow
    {
        public List<string> Calls { get; } = [];
        public bool Hidden { get; private set; }
        public Func<CancellationToken, Task>? OnHide { get; init; }

        public ScreenRect? VisibleBounds => bounds;

        public async Task HideAsync(CancellationToken cancellationToken)
        {
            Calls.Add("hide");
            Hidden = true;
            if (OnHide is not null)
            {
                await OnHide(cancellationToken);
            }
        }

        public void Restore()
        {
            Calls.Add("restore");
            Hidden = false;
        }
    }

    [Fact]
    public void Decision_follows_the_intersection()
    {
        Assert.True(OwnWindowCapture.NeedsHiding(new ScreenRect(100, 100, 960, 720), Monitor));
        Assert.False(OwnWindowCapture.NeedsHiding(new ScreenRect(2000, 100, 960, 720), Monitor));
        Assert.False(OwnWindowCapture.NeedsHiding(null, Monitor)); // 최소화했거나 보이지 않음
    }

    [Fact]
    public async Task Window_on_the_captured_monitor_is_hidden_during_the_capture_and_restored_after()
    {
        var window = new FakeWindow(new ScreenRect(100, 100, 960, 720));
        bool? hiddenDuringCapture = null;

        var result = await OwnWindowCapture.CaptureAsync(window, Monitor, () =>
        {
            window.Calls.Add("capture");
            hiddenDuringCapture = window.Hidden;
            return "image";
        });

        Assert.Equal("image", result);
        Assert.True(hiddenDuringCapture);
        Assert.Equal(["hide", "capture", "restore"], window.Calls);
        Assert.False(window.Hidden);
    }

    [Fact]
    public async Task Window_on_another_monitor_is_left_alone()
    {
        var window = new FakeWindow(new ScreenRect(2000, 100, 960, 720));

        var result = await OwnWindowCapture.CaptureAsync(window, Monitor, () =>
        {
            window.Calls.Add("capture");
            return "image";
        });

        Assert.Equal("image", result);
        Assert.Equal(["capture"], window.Calls);
    }

    [Fact]
    public async Task Minimised_window_is_left_alone()
    {
        var window = new FakeWindow(null);

        await OwnWindowCapture.CaptureAsync(window, Monitor, () => "image");

        Assert.Empty(window.Calls);
    }

    [Fact]
    public async Task Window_is_restored_when_the_capture_fails()
    {
        var window = new FakeWindow(new ScreenRect(100, 100, 960, 720));

        await Assert.ThrowsAsync<InvalidOperationException>(() => OwnWindowCapture.CaptureAsync<string>(
            window, Monitor, () => throw new InvalidOperationException("capture failed")));

        Assert.Equal(["hide", "restore"], window.Calls);
        Assert.False(window.Hidden);
    }

    [Fact]
    public async Task Window_is_restored_when_cancelled_while_waiting_for_the_repaint()
    {
        using var cts = new CancellationTokenSource();
        var window = new FakeWindow(new ScreenRect(100, 100, 960, 720))
        {
            // 숨긴 뒤 기다리는 동안 사용자가 "중지"를 누른 경우
            OnHide = async ct =>
            {
                cts.Cancel();
                await Task.Delay(Timeout.Infinite, ct);
            },
        };
        var captured = false;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => OwnWindowCapture.CaptureAsync(
            window, Monitor, () =>
            {
                captured = true;
                return "image";
            }, cts.Token));

        Assert.False(captured);
        Assert.Equal(["hide", "restore"], window.Calls);
        Assert.False(window.Hidden);
    }

    [Fact]
    public async Task Window_is_restored_when_hiding_itself_fails()
    {
        var window = new FakeWindow(new ScreenRect(100, 100, 960, 720))
        {
            OnHide = _ => throw new InvalidOperationException("hide failed"),
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => OwnWindowCapture.CaptureAsync(window, Monitor, () => "image"));

        Assert.Equal(["hide", "restore"], window.Calls);
    }

    [Fact]
    public async Task Cancellation_noticed_right_after_hiding_skips_the_capture()
    {
        using var cts = new CancellationTokenSource();
        var window = new FakeWindow(new ScreenRect(100, 100, 960, 720))
        {
            OnHide = _ =>
            {
                cts.Cancel();
                return Task.CompletedTask;
            },
        };
        var captured = false;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => OwnWindowCapture.CaptureAsync(
            window, Monitor, () =>
            {
                captured = true;
                return "image";
            }, cts.Token));

        Assert.False(captured);
        Assert.Equal(["hide", "restore"], window.Calls);
    }

    // ---- 캡처 관문과 함께 ----

    private static Func<CancellationToken, Task<LiveDataResult>> Probe(LiveDataStatus status) =>
        _ => Task.FromResult(new LiveDataResult(status, null));

    private static Func<CancellationToken, Task<byte[]>> CaptureHiding(FakeWindow window) => ct =>
        OwnWindowCapture.CaptureAsync(window, Monitor, () =>
        {
            window.Calls.Add("capture");
            return new byte[] { 1 };
        }, ct);

    [Theory]
    [InlineData(LiveDataStatus.Ok)]
    [InlineData(LiveDataStatus.NotReady)]
    public async Task Window_is_never_hidden_when_the_gate_refuses(LiveDataStatus status)
    {
        var window = new FakeWindow(new ScreenRect(100, 100, 960, 720));
        var draft = new ChatDraft();

        Assert.Null(await CaptureGate.CaptureIfNoGameAsync(Probe(status), CaptureHiding(window)));
        Assert.Equal(ScreenAttachResult.GameRunning, await draft.AttachScreenAsync(Probe(status), CaptureHiding(window)));
        Assert.Null((await draft.ImageForChampSelectAsync(Probe(status), CaptureHiding(window))).Jpeg);

        Assert.Empty(window.Calls);
    }

    [Fact]
    public async Task Probe_runs_before_the_window_is_hidden()
    {
        var window = new FakeWindow(new ScreenRect(100, 100, 960, 720));
        var draft = new ChatDraft();

        var result = await draft.AttachScreenAsync(
            _ =>
            {
                window.Calls.Add("probe");
                return Task.FromResult(new LiveDataResult(LiveDataStatus.NotRunning, null));
            },
            CaptureHiding(window));

        Assert.Equal(ScreenAttachResult.Attached, result);
        Assert.Equal(["probe", "hide", "capture", "restore"], window.Calls);
    }

    [Fact]
    public async Task Pasted_image_for_champ_select_never_hides_the_window()
    {
        var window = new FakeWindow(new ScreenRect(100, 100, 960, 720));
        var draft = new ChatDraft();
        draft.AttachPastedImage([5]);

        var image = await draft.ImageForChampSelectAsync(Probe(LiveDataStatus.NotRunning), CaptureHiding(window));

        Assert.Equal(new byte[] { 5 }, image.Jpeg);
        Assert.Empty(window.Calls);
    }
}
