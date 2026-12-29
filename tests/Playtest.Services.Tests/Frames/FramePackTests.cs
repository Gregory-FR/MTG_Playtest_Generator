using System.Net;
using System.Security.Cryptography;
using System.Text;
using Playtest.Core.Cards;
using Playtest.Rendering.Creator.Real;
using Playtest.Services.Frames;
using Playtest.Services.Images;
using Playtest.Services.Tests.Web;
using Playtest.Services.Web;
using SkiaSharp;

namespace Playtest.Services.Tests.Frames;

public sealed class FramePackTests : IDisposable
{
    private const string Symbol = "img/manaSymbols/t.svg", Frame = "img/frames/a.png";
    private static readonly byte[] SymbolFile = Encoding.UTF8.GetBytes("<svg/>");
    private static readonly byte[] FrameFile = Picture();
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static byte[] Picture()
    {
        using var bitmap = new SKBitmap(40, 60);
        bitmap.Erase(new SKColor(10, 200, 30, 255));
        return bitmap.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    private static FakeWeb Web(byte[] symbol) => new(r => new HttpResponseMessage(HttpStatusCode.OK)
    {
        Content = new ByteArrayContent(r.RequestUri!.AbsolutePath.EndsWith(Symbol, StringComparison.Ordinal) ? symbol : FrameFile),
    });

    private FramePack Pack(FakeWeb web) => new(new AllowedHttp([FramePack.Host], web), new WorkerImageSanitizer(), _folder.Path,
        new Dictionary<string, FramePack.Entry> { [Symbol] = Entry(SymbolFile), [Frame] = Entry(FrameFile) });

    private static FramePack.Entry Entry(byte[] file) => new(Convert.ToHexStringLower(SHA256.HashData(file)), file.Length);

    [Fact]
    public async Task Files_are_downloaded_once_and_pictures_are_redrawn()
    {
        var web = Web(SymbolFile);
        using (var pack = Pack(web))
        {
            await Task.WhenAll(pack.FetchAsync([Symbol, Frame], Cancel), pack.FetchAsync([Frame], Cancel));
            Assert.Equal(SymbolFile, pack.Read(Symbol));
            using var picture = SKBitmap.Decode(pack.Read(Frame));
            Assert.Equal((40, 60, new SKColor(10, 200, 30)), (picture.Width, picture.Height, picture.GetPixel(5, 5)));
        }
        using var later = Pack(web);
        await later.FetchAsync([Symbol, Frame], Cancel);
        Assert.Equal(2, web.Requests.Count);
        Assert.All(web.Requests, r => Assert.StartsWith("/Investigamer/cardconjurer/2fcddba8966156d484cedf54d8214996748dd5e1/", r.AbsolutePath, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("<svG/>")]
    [InlineData("<svg/> ")]
    [InlineData("<svg")]
    public async Task A_file_that_is_not_the_checked_one_is_never_kept(string swapped)
    {
        using var pack = Pack(Web(Encoding.UTF8.GetBytes(swapped)));
        await Assert.ThrowsAsync<OutsideServiceException>(() => pack.FetchAsync([Symbol], Cancel));
        Assert.Empty(Directory.EnumerateFiles(_folder.Path, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task A_symbol_changed_on_this_PC_is_refused()
    {
        using var pack = Pack(Web(SymbolFile));
        await pack.FetchAsync([Symbol], Cancel);
        await File.WriteAllTextAsync(Assert.Single(Directory.GetFiles(Path.Combine(_folder.Path, "frames"))), "<bad/>", Cancel);
        Assert.Throws<InvalidDataException>(() => pack.Read(Symbol));
    }

    [Fact]
    public async Task Files_outside_the_list_cannot_be_asked_for()
    {
        var web = Web(SymbolFile);
        using var pack = Pack(web);
        await Assert.ThrowsAsync<ArgumentException>(() => pack.FetchAsync(["launcher.exe"], Cancel));
        Assert.Empty(web.Requests);
    }

    [Fact]
    public void The_real_list_holds_only_pictures_fonts_and_symbols_and_covers_every_frame()
    {
        var list = FramePack.ReadList();
        Assert.All(list, f =>
        {
            Assert.Matches(@"\A(img/(frames|manaSymbols|setSymbols/official)/[\w/-]+\.(png|svg)|fonts/[\w -]+\.(ttf|otf))\z", f.Key);
            Assert.Matches(@"\A[0-9a-f]{64}\z", f.Value.Sha256);
            Assert.InRange(f.Value.Bytes, 1, 10_000_000);
        });
        // The frames work out what they need from the list, so asking is enough to prove it's there.
        using var pack = new FramePack(new AllowedHttp([FramePack.Host], Web([])), new WorkerImageSanitizer(), _folder.Path);
        foreach (var style in RealFrames.All(new FrameParts(pack)))
            foreach (var cost in new[] { "{W}", "{U}", "{B}", "{R}", "{G}", "{W}{U}", "{W}{U}{B}", "{X}{2/W}{G/U}{R/P}{S}{C}{E}{Q}", "" })
                foreach (var type in new[] { "Creature", "Legendary Artifact", "Artifact — Vehicle", "Land — Plains", "Land — Swamp Forest", "Land" })
                    Assert.All(style.Parts(new() { ManaCost = cost, TypeLine = type }), n => Assert.Contains(n, (IDictionary<string, FramePack.Entry>)list));
    }
}
