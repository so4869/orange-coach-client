namespace OrangeCoach.Core.Imaging;

public static class ImageSizing
{
    public const int MaxLongEdge = 1568;
    public const long JpegQuality = 85;

    /// <summary>긴 변이 maxLongEdge 이하가 되도록 비율을 유지해 줄인 크기. 이미 작으면 그대로 돌려준다.</summary>
    public static (int Width, int Height) FitWithin(int width, int height, int maxLongEdge = MaxLongEdge)
    {
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "이미지 크기는 0보다 커야 합니다.");
        }
        if (maxLongEdge <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxLongEdge));
        }
        var longEdge = Math.Max(width, height);
        if (longEdge <= maxLongEdge)
        {
            return (width, height);
        }
        var scale = (double)maxLongEdge / longEdge;
        var w = Math.Clamp((int)Math.Round(width * scale), 1, maxLongEdge);
        var h = Math.Clamp((int)Math.Round(height * scale), 1, maxLongEdge);
        return (w, h);
    }
}
