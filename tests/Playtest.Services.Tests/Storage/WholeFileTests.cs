using System.Text;
using Playtest.Services.Storage;

namespace Playtest.Services.Tests.Storage;

public sealed class WholeFileTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private string Target => Path.Combine(_folder.Path, "Exports", "deck.pdf");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static Task One(Stream file, CancellationToken cancel) => file.WriteAsync(new byte[] { 1 }, cancel).AsTask();

    private static async Task Half(Stream file) => await file.WriteAsync(Encoding.ASCII.GetBytes("half"));

    [Fact]
    public async Task A_finished_file_replaces_the_old_one()
    {
        for (var i = 0; i < 2; i++)
            await WholeFile.WriteAsync(Target, (f, c) => f.WriteAsync(new[] { (byte)i }, c).AsTask(), Cancel);
        Assert.Equal([1], await File.ReadAllBytesAsync(Assert.Single(_folder.Files), Cancel));
    }

    [Fact]
    public async Task A_file_that_cannot_be_put_in_place_for_a_moment_is_tried_again()
    {
        Directory.CreateDirectory(Target); // stands in for a virus scanner
        var writing = WholeFile.WriteAsync(Target, (f, _) => Half(f), Cancel);
        await Task.Delay(30, Cancel);
        Directory.Delete(Target);
        await writing;
        Assert.Equal([Target], _folder.Files);
    }

    [Fact]
    public async Task A_failed_or_cancelled_file_leaves_nothing_and_keeps_the_old_one()
    {
        await Assert.ThrowsAsync<IOException>(() => WholeFile.WriteAsync(Target, async (f, _) =>
        {
            await Half(f);
            throw new IOException("Disk full");
        }, Cancel));
        Assert.Empty(_folder.Files);

        await File.WriteAllTextAsync(Target, "old", Cancel);
        using var cancel = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => WholeFile.WriteAsync(Target, async (f, _) =>
        {
            await Half(f);
            cancel.Cancel();
        }, cancel.Token));
        Assert.Equal("old", await File.ReadAllTextAsync(Assert.Single(_folder.Files), Cancel));
    }

    [Fact]
    public async Task A_file_that_is_in_use_for_a_moment_is_tried_again()
    {
        var tries = 0;
        await WholeFile.WriteAsync(Target, One, isSameForever: false, (from, to) =>
        {
            if (++tries < 3) throw new UnauthorizedAccessException("In use.");
            File.Move(from, to);
        }, Cancel);
        Assert.Equal([1], await File.ReadAllBytesAsync(Target, Cancel));
        Assert.Single(_folder.Files);
    }

    [Fact]
    public async Task The_same_picture_saved_twice_at_once_is_no_problem()
    {
        await WholeFile.WriteAsync(Target, One, isSameForever: true, (_, to) =>
        {
            File.WriteAllBytes(to, [1]); // the other one was quicker, and its file is already being shown
            throw new UnauthorizedAccessException("In use.");
        }, Cancel);
        Assert.Equal([Target], _folder.Files);

        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => WholeFile.WriteOnceAsync(Path.Combine(_folder.Path, "b.png"), new byte[] { 2 }, Cancel)));
        Assert.Equal(2, _folder.Files.Length);
    }

    [Fact]
    public async Task A_lasting_problem_is_still_reported_and_leaves_nothing_behind()
    {
        await Assert.ThrowsAsync<IOException>(() => WholeFile.WriteAsync(Target, One, isSameForever: true, (_, _) => throw new IOException("Broken."), Cancel));
        Assert.Empty(_folder.Files);
    }
}
