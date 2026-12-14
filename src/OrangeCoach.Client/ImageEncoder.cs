using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using OrangeCoach.Core.Imaging;

namespace OrangeCoach.Client;

/// <summary>server로 보낼 이미지 만들기. 캡처한 화면과 붙여 넣은 이미지가 같은 길을 지난다.</summary>
internal static class ImageEncoder
{
    /// <summary>읽을 이미지 파일의 크기 상한</summary>
    public const long MaxFileBytes = 50L * 1024 * 1024;

    /// <summary>긴 변이 1568px 이하가 되게 줄이고 JPEG로 만든다.</summary>
    public static byte[] ToUploadJpeg(Image source)
    {
        var (width, height) = ImageSizing.FitWithin(source.Width, source.Height);
        using var target = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(target))
        using (var attributes = new ImageAttributes())
        {
            // 투명한 부분이 있는 이미지는 흰 바탕 위에 그린다. JPEG에는 투명도가 없다.
            g.Clear(Color.White);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            // 가장자리에 어두운 테두리가 생기지 않게 한다.
            attributes.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(source, new Rectangle(0, 0, width, height), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
        }
        return EncodeJpeg(target);
    }

    /// <summary>이미지 파일(.png, .jpg, .jpeg)을 읽어 같은 방식으로 만든다.</summary>
    public static byte[] FileToUploadJpeg(string path)
    {
        if (new FileInfo(path).Length > MaxFileBytes)
        {
            throw new IOException("이미지 파일이 너무 큽니다.");
        }
        // 파일을 잡아 두지 않도록 memory로 읽은 뒤 연다.
        using var stream = new MemoryStream(File.ReadAllBytes(path));
        using var image = Image.FromStream(stream);
        return ToUploadJpeg(image);
    }

    private static byte[] EncodeJpeg(Bitmap bitmap)
    {
        var codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
        using var parameters = new EncoderParameters(1);
        parameters.Param[0] = new EncoderParameter(Encoder.Quality, ImageSizing.JpegQuality);
        using var stream = new MemoryStream();
        bitmap.Save(stream, codec, parameters);
        return stream.ToArray();
    }
}
