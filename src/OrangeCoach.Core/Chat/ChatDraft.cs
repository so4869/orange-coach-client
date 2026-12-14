using System.Text.Json.Nodes;
using OrangeCoach.Core.Live;

namespace OrangeCoach.Core.Chat;

public enum ScreenAttachResult
{
    Attached,
    /// <summary>게임이 돌고 있어 캡처하지 않았다.</summary>
    GameRunning,
}

public enum DraftImageSource
{
    /// <summary>툴이 "화면 첨부"로 캡처한 화면. 캡처 관문을 지난 것이다.</summary>
    Capture,
    /// <summary>사용자가 직접 찍어 붙여 넣은 이미지. 게임 중에도 받는다.</summary>
    Pasted,
}

/// <summary>첨부한 이미지 한 장 (JPEG)</summary>
public sealed record DraftImage(byte[] Jpeg, DraftImageSource Source);

/// <summary>챔피언 선택 분석에 쓸 이미지. Jpeg가 null이면 게임 중이라 캡처하지 않은 것이다.</summary>
public sealed record ChampSelectImage(byte[]? Jpeg, DraftImage? Pasted);

/// <summary>
/// 다음 대화 메시지에 붙일 첨부. 사용자가 첨부하거나 붙여 넣었을 때만 채워진다.
/// 툴이 찍는 화면은 캡처 관문을 지나야 하고, 게임 정보는 이름을 지운 것만 들어온다.
/// 이미지는 한 장만 두며 새로 첨부하면 바뀐다.
/// </summary>
public sealed class ChatDraft
{
    public DraftImage? Image { get; private set; }

    /// <summary>첨부한 게임 정보. 항상 LiveDataSanitizer를 거친 것이다.</summary>
    public JsonObject? LiveData { get; private set; }

    public bool HasImage => Image is not null;

    public bool HasPastedImage => Image is { Source: DraftImageSource.Pasted };

    public bool HasLiveData => LiveData is not null;

    /// <summary>
    /// 게임이 돌고 있지 않을 때만 capture를 불러 화면을 첨부한다.
    /// 거절되면 capture를 부르지 않으며, 이미 첨부해 둔 이미지는 그대로 둔다.
    /// </summary>
    public async Task<ScreenAttachResult> AttachScreenAsync(
        Func<CancellationToken, Task<LiveDataResult>> probe,
        Func<CancellationToken, Task<byte[]>> capture,
        CancellationToken cancellationToken = default)
    {
        var jpeg = await CaptureGate.CaptureIfNoGameAsync(probe, capture, cancellationToken).ConfigureAwait(false);
        if (jpeg is null)
        {
            return ScreenAttachResult.GameRunning;
        }
        Image = new DraftImage(jpeg, DraftImageSource.Capture);
        return ScreenAttachResult.Attached;
    }

    /// <summary>
    /// 사용자가 붙여 넣은 이미지를 첨부한다. 툴이 찍은 것이 아니므로 게임 실행 여부를 확인하지 않는다.
    /// </summary>
    public void AttachPastedImage(byte[] jpeg)
    {
        ArgumentNullException.ThrowIfNull(jpeg);
        Image = new DraftImage(jpeg, DraftImageSource.Pasted);
    }

    /// <summary>
    /// 챔피언 선택 분석에 쓸 이미지를 정한다. 붙여 넣은 이미지가 있으면 그것을 쓰고 probe와 capture를 부르지 않는다.
    /// 없으면 캡처 관문을 지나 직접 찍는다.
    /// </summary>
    public async Task<ChampSelectImage> ImageForChampSelectAsync(
        Func<CancellationToken, Task<LiveDataResult>> probe,
        Func<CancellationToken, Task<byte[]>> capture,
        CancellationToken cancellationToken = default)
    {
        if (Image is { Source: DraftImageSource.Pasted } pasted)
        {
            return new ChampSelectImage(pasted.Jpeg, pasted);
        }
        var jpeg = await CaptureGate.CaptureIfNoGameAsync(probe, capture, cancellationToken).ConfigureAwait(false);
        return new ChampSelectImage(jpeg, null);
    }

    /// <summary>Live Client Data를 지금 읽어 이름을 지운 뒤 첨부한다. Ok가 아니면 아무것도 첨부하지 않는다.</summary>
    public async Task<LiveDataStatus> AttachLiveDataAsync(
        Func<CancellationToken, Task<LiveDataResult>> probe,
        CancellationToken cancellationToken = default)
    {
        var result = await probe(cancellationToken).ConfigureAwait(false);
        if (result.Status != LiveDataStatus.Ok)
        {
            return result.Status;
        }
        if (result.Data is null)
        {
            return LiveDataStatus.NotReady;
        }
        LiveData = LiveDataSanitizer.Sanitize(result.Data);
        return LiveDataStatus.Ok;
    }

    /// <summary>
    /// 답변을 끝까지 받은 뒤 부른다. 보낸 첨부만 비운다.
    /// 답변을 받는 동안 새로 붙여 넣은 이미지는 다음 메시지를 위해 남겨 둔다.
    /// </summary>
    public void MarkSent(DraftImage? sentImage, JsonObject? sentLiveData)
    {
        if (sentImage is not null && ReferenceEquals(Image, sentImage))
        {
            Image = null;
        }
        if (sentLiveData is not null && ReferenceEquals(LiveData, sentLiveData))
        {
            LiveData = null;
        }
    }

    public void RemoveImage() => Image = null;

    public void RemoveLiveData() => LiveData = null;

    public void Clear()
    {
        Image = null;
        LiveData = null;
    }
}
