using System.Drawing.Imaging;

namespace OrangeCoach.Client;

/// <summary>모니터 전체 캡처. 게임 프로세스나 창에 붙지 않고 화면만 복사한다.</summary>
internal static class ScreenCapture
{
    /// <summary>모니터 영역(Screen.Bounds)을 그대로 복사한다. 돌려받은 Bitmap은 부른 쪽이 Dispose한다.</summary>
    public static Bitmap Capture(Rectangle screenBounds)
    {
        var bitmap = new Bitmap(screenBounds.Width, screenBounds.Height, PixelFormat.Format24bppRgb);
        try
        {
            using var g = Graphics.FromImage(bitmap);
            g.CopyFromScreen(screenBounds.Location, Point.Empty, screenBounds.Size, CopyPixelOperation.SourceCopy);
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }
}
