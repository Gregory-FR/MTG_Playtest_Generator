using Playtest.Core.Images;
using Playtest.Services.Drives;

namespace Playtest.Services.Images;

public sealed class DownloadedImages(IEnumerable<FetchedImages> lists) : IDownloadedImages
{
    private IReadOnlyCollection<string>? _before = [.. lists.SelectMany(l => l.LibraryKeys).Distinct()];

    public IReadOnlyCollection<string> TakeFromBefore() => Interlocked.Exchange(ref _before, null) ?? [];
}
