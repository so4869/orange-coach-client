using OrangeCoach.Core.Imaging;

namespace OrangeCoach.Core.Tests;

public class ImageSizingTests
{
    [Theory]
    [InlineData(1920, 1080, 1568, 882)]
    [InlineData(2560, 1440, 1568, 882)]
    [InlineData(3840, 2160, 1568, 882)]
    [InlineData(3440, 1440, 1568, 656)]
    [InlineData(1080, 1920, 882, 1568)]
    [InlineData(1568, 900, 1568, 900)]
    [InlineData(1280, 720, 1280, 720)]
    [InlineData(5000, 1, 1568, 1)]
    public void Long_edge_is_at_most_1568(int width, int height, int expectedWidth, int expectedHeight)
    {
        Assert.Equal((expectedWidth, expectedHeight), ImageSizing.FitWithin(width, height));
    }

    [Fact]
    public void Rejects_empty_image()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageSizing.FitWithin(0, 100));
    }
}

public class TextNormalizerTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("a\nb", "a\r\nb")]
    [InlineData("a\r\nb", "a\r\nb")]
    [InlineData("a\r", "a")]
    [InlineData("\nb", "\r\nb")]
    public void Converts_to_windows_newlines(string? input, string expected)
    {
        Assert.Equal(expected, TextNormalizer.ToWindowsNewlines(input));
    }

    [Fact]
    public void Split_crlf_across_chunks_gives_one_newline()
    {
        var joined = TextNormalizer.ToWindowsNewlines("a\r") + TextNormalizer.ToWindowsNewlines("\nb");
        Assert.Equal("a\r\nb", joined);
    }
}
