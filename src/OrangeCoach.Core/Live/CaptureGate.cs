namespace OrangeCoach.Core.Live;

/// <summary>게임 중에는 화면을 캡처하지 않는다는 규칙을 한곳에서 지킨다.</summary>
public static class CaptureGate
{
    /// <summary>
    /// 게임이 돌고 있으면 capture를 부르지 않고 null을 돌려준다.
    /// 창을 숨기는 일도 capture 안에서 하므로, 거절되면 창도 숨기지 않는다.
    /// </summary>
    public static async Task<T?> CaptureIfNoGameAsync<T>(
        Func<CancellationToken, Task<LiveDataResult>> probe,
        Func<CancellationToken, Task<T>> capture,
        CancellationToken cancellationToken = default) where T : class
    {
        var result = await probe(cancellationToken).ConfigureAwait(false);
        if (result.GameRunning)
        {
            return null;
        }
        cancellationToken.ThrowIfCancellationRequested();
        return await capture(cancellationToken).ConfigureAwait(false);
    }
}
