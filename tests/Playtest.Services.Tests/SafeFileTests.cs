namespace Playtest.Services.Tests;

public sealed class SafeFileTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private string Target => Path.Combine(_folder.Path, "a.png");

    public void Dispose() => _folder.Dispose();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_file_that_is_in_use_for_a_moment_is_tried_again()
    {
        var tries = 0;
        await SafeFile.WriteAsync(Target, new byte[] { 1 }, false, (from, to) =>
        {
            if (++tries < 3) throw new UnauthorizedAccessException("In use.");
            File.Move(from, to);
        }, Cancel);
        Assert.Equal([1], await File.ReadAllBytesAsync(Target, Cancel));
        Assert.Single(Directory.GetFiles(_folder.Path));
    }

    [Fact]
    public async Task The_same_picture_saved_twice_at_once_is_no_problem()
    {
        await SafeFile.WriteAsync(Target, new byte[] { 1 }, true, (_, to) =>
        {
            File.WriteAllBytes(to, [1]); // the other one was quicker, and its file is already being shown
            throw new UnauthorizedAccessException("In use.");
        }, Cancel);
        Assert.Equal([Target], Directory.GetFiles(_folder.Path));

        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => SafeFile.WriteOnceAsync(Path.Combine(_folder.Path, "b.png"), new byte[] { 2 }, Cancel)));
        Assert.Equal(2, Directory.GetFiles(_folder.Path).Length);
    }

    [Fact]
    public async Task A_lasting_problem_is_still_reported_and_leaves_nothing_behind()
    {
        await Assert.ThrowsAsync<IOException>(() => SafeFile.WriteAsync(Target, new byte[] { 1 }, true, (_, _) => throw new IOException("Broken."), Cancel));
        Assert.Empty(Directory.GetFiles(_folder.Path));
    }
}
