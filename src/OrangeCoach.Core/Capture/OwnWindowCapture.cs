namespace OrangeCoach.Core.Capture;

/// <summary>
/// 이 툴 자신의 창. 캡처에서 빼기 위해 잠깐 숨겼다가 되돌리는 데만 쓴다.
/// 다른 프로그램의 창은 다루지 않는다.
/// </summary>
public interface IOwnWindow
{
    /// <summary>화면에 보이는 창의 영역. 최소화했거나 보이지 않으면 null이다.</summary>
    ScreenRect? VisibleBounds { get; }

    /// <summary>창을 보이지 않게 하고 화면이 다시 그려질 때까지 기다린다.</summary>
    Task HideAsync(CancellationToken cancellationToken);

    /// <summary>창을 원래대로 보이게 한다. 숨기지 않은 상태에서 불러도 문제가 없어야 한다.</summary>
    void Restore();
}

/// <summary>
/// 모니터가 하나일 때 우리 창이 캡처에 찍히지 않게 한다.
/// 캡처할 모니터와 창이 겹칠 때만 숨기고, 겹치지 않으면(모니터 두 대) 바로 찍는다.
/// </summary>
public static class OwnWindowCapture
{
    public static bool NeedsHiding(ScreenRect? windowBounds, ScreenRect monitor) =>
        windowBounds is { } bounds && bounds.Intersects(monitor);

    /// <summary>
    /// 캡처 관문을 지난 뒤에만 부른다. 숨긴 창은 capture가 실패하거나 취소되어도 반드시 되돌린다.
    /// </summary>
    public static async Task<T> CaptureAsync<T>(
        IOwnWindow window,
        ScreenRect monitor,
        Func<T> capture,
        CancellationToken cancellationToken = default)
    {
        if (!NeedsHiding(window.VisibleBounds, monitor))
        {
            return capture();
        }
        try
        {
            // 숨기는 도중에 실패하거나 취소되어도 되돌리도록 try 안에서 숨긴다.
            await window.HideAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return capture();
        }
        finally
        {
            window.Restore();
        }
    }
}
