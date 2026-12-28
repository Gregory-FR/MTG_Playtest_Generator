using Playtest.Core.Drives;

namespace Playtest.Core.Tests.Drives;

public class DriveLinkTests
{
    [Theory]
    [InlineData("https://drive.google.com/drive/folders/abcDEF_123-x")]
    [InlineData("  https://drive.google.com/drive/folders/abcDEF_123-x?usp=sharing#frag ")]
    [InlineData("https://drive.google.com/drive/u/0/folders/abcDEF_123-x/")]
    [InlineData("https://drive.google.com/open?id=abcDEF_123-x")]
    [InlineData("https://drive.google.com/open?usp=x&id=abcDEF_123-x&y=z")]
    [InlineData("https://drive.google.com/embeddedfolderview?id=abcDEF_123-x#list")]
    [InlineData("drive.google.com/drive/folders/abcDEF_123-x")]
    [InlineData("abcDEF_123-x")]
    public void Every_usual_form_gives_the_id_and_nothing_else(string text)
    {
        Assert.True(DriveLink.TryReadFolderId(text, out var id, out _));
        Assert.Equal("abcDEF_123-x", id);
    }

    [Theory]
    [InlineData("", "Paste the link")]
    [InlineData("short", "isn't to Google Drive")]
    [InlineData("two words", "isn't")]
    [InlineData("https://example.com/drive/folders/abcDEF_123-x", "isn't to Google Drive")]
    [InlineData("https://drive.google.com.example.com/drive/folders/abcDEF_123-x", "isn't to Google Drive")]
    [InlineData("https://drive.google.com@example.com/drive/folders/abcDEF_123-x", "isn't to Google Drive")]
    [InlineData("https://drive.google.com:8080/drive/folders/abcDEF_123-x", "isn't to Google Drive")]
    [InlineData("javascript://drive.google.com/drive/folders/abcDEF_123-x", "isn't a link")]
    [InlineData("https://drive.google.com/file/d/abcDEF_123-x/view", "single file")]
    [InlineData("https://drive.google.com/drive/my-drive", "no folder")]
    [InlineData("https://drive.google.com/drive/folders/abc%2F..%2F123456", "no folder")]
    [InlineData("https://drive.google.com/open?id=../../etc/passwd", "no folder")]
    public void Anything_else_is_refused_with_a_reason(string text, string reason)
    {
        Assert.False(DriveLink.TryReadFolderId(text, out var id, out var problem));
        Assert.Null(id);
        Assert.Contains(reason, problem);
    }
}
