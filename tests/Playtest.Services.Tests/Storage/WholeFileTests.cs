using System.Text;
using Playtest.Services.Storage;

namespace Playtest.Services.Tests.Storage;

public sealed class WholeFileTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private string Target => Path.Combine(_folder.Path, "Exports", "deck.pdf");

    private static async Task Half(Stream file) => await file.WriteAsync(Encoding.ASCII.GetBytes("half"));

    [Fact]
    public async Task A_finished_file_replaces_the_old_one()
    {
        for (var i = 0; i < 2; i++)
            await WholeFile.WriteAsync(Target, (f, c) => f.WriteAsync(new[] { (byte)i }, c).AsTask(), TestContext.Current.CancellationToken);
        Assert.Equal([1], await File.ReadAllBytesAsync(Assert.Single(_folder.Files), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_failed_or_cancelled_file_leaves_nothing_and_keeps_the_old_one()
    {
        await Assert.ThrowsAsync<IOException>(() => WholeFile.WriteAsync(Target, async (f, _) =>
        {
            await Half(f);
            throw new IOException("Disk full");
        }, TestContext.Current.CancellationToken));
        Assert.Empty(_folder.Files);

        await File.WriteAllTextAsync(Target, "old", TestContext.Current.CancellationToken);
        using var cancel = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => WholeFile.WriteAsync(Target, async (f, _) =>
        {
            await Half(f);
            cancel.Cancel();
        }, cancel.Token));
        Assert.Equal("old", await File.ReadAllTextAsync(Assert.Single(_folder.Files), TestContext.Current.CancellationToken));
    }
}
