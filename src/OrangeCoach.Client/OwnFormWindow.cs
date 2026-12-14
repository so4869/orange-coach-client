using OrangeCoach.Core.Capture;

namespace OrangeCoach.Client;

/// <summary>
/// 이 툴의 창을 캡처에서 잠깐 빼기 위한 구현. 모니터가 하나일 때 우리 창이 화면을 가리기 때문이다.
/// 투명도만 바꾸므로 창의 위치, 크기, 상태, focus는 그대로이다. 다른 프로그램의 창은 건드리지 않는다.
/// </summary>
internal sealed class OwnFormWindow(Form form) : IOwnWindow
{
    /// <summary>투명하게 만든 뒤 화면이 다시 그려지기를 기다리는 시간</summary>
    private static readonly TimeSpan RepaintWait = TimeSpan.FromMilliseconds(200);

    public ScreenRect? VisibleBounds
    {
        get
        {
            if (form.IsDisposed || !form.IsHandleCreated)
            {
                return null;
            }
            // 캡처는 UI thread 밖에서 돌 수 있으므로 창은 UI thread에서 읽는다.
            return form.Invoke(() =>
            {
                if (!form.Visible || form.WindowState == FormWindowState.Minimized)
                {
                    return (ScreenRect?)null;
                }
                if (form.WindowState == FormWindowState.Maximized)
                {
                    // 최대화한 창의 영역은 모니터 밖으로 조금 넘어가 있으므로 창이 놓인 모니터의 영역으로 본다.
                    var screen = Screen.FromControl(form).Bounds;
                    return new ScreenRect(screen.X, screen.Y, screen.Width, screen.Height);
                }
                var bounds = form.Bounds;
                var border = Math.Max(0, (bounds.Width - form.ClientSize.Width) / 2);
                return new ScreenRect(bounds.X, bounds.Y, bounds.Width, bounds.Height).WithoutSideBorders(border);
            });
        }
    }

    public async Task HideAsync(CancellationToken cancellationToken)
    {
        form.Invoke(() => form.Opacity = 0);
        await Task.Delay(RepaintWait, cancellationToken).ConfigureAwait(false);
    }

    public void Restore()
    {
        try
        {
            if (!form.IsDisposed && form.IsHandleCreated)
            {
                form.Invoke(() => form.Opacity = 1);
            }
        }
        catch (Exception e) when (e is ObjectDisposedException or InvalidOperationException)
        {
            // 창을 닫는 중이다. 되돌릴 창이 없다.
        }
    }
}
