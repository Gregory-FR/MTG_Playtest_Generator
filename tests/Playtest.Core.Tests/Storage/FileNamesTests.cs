using Playtest.Core.Storage;

namespace Playtest.Core.Tests.Storage;

public class FileNamesTests
{
    [Theory]
    [InlineData("My deck", "My deck")]
    [InlineData("Fire // Ice: the \"best\"?", "Fire Ice the best")]
    [InlineData("..\\..\\Windows", "Windows")]
    [InlineData("../../etc/passwd", "etc passwd")]
    [InlineData("deck...", "deck")]
    [InlineData("CON", "_CON")]
    [InlineData("nul.txt", "_nul.txt")]
    [InlineData("???", "Playtest cards")]
    public void Any_text_becomes_a_safe_file_name(string text, string expected) =>
        Assert.Equal(expected, FileNames.Clean(text));

    [Fact]
    public void Long_names_are_shortened() => Assert.InRange(FileNames.Clean(new string('a', 500)).Length, 1, 80);
}
