namespace OrangeCoach.Core.Chat;

public enum PasteAction
{
    /// <summary>입력 상자의 기본 붙여넣기에 맡긴다.</summary>
    PasteText,
    /// <summary>clipboard의 이미지를 첨부한다.</summary>
    AttachImage,
    /// <summary>clipboard에 든 이미지 파일 하나를 첨부한다.</summary>
    AttachImageFile,
}

/// <summary>입력 상자에서 Ctrl+V를 눌렀을 때 무엇을 할지 정한다.</summary>
public static class PasteRules
{
    private static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg"];

    /// <summary>글자가 있으면 평소처럼 글자를 붙여 넣는다. 글자가 없을 때만 이미지를 첨부한다.</summary>
    public static PasteAction Decide(bool hasText, bool hasImage, IReadOnlyList<string>? files)
    {
        if (hasText)
        {
            return PasteAction.PasteText;
        }
        if (hasImage)
        {
            return PasteAction.AttachImage;
        }
        return SingleImageFile(files) is null ? PasteAction.PasteText : PasteAction.AttachImageFile;
    }

    /// <summary>파일이 정확히 하나이고 .png, .jpg, .jpeg일 때만 그 경로를 돌려준다.</summary>
    public static string? SingleImageFile(IReadOnlyList<string>? files)
    {
        if (files is not { Count: 1 } || string.IsNullOrWhiteSpace(files[0]))
        {
            return null;
        }
        var extension = Path.GetExtension(files[0]);
        return ImageExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase) ? files[0] : null;
    }
}
