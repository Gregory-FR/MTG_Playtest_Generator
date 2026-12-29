using Playtest.Core.Images;

namespace Playtest.Rendering.Tests;

/// <summary>Has only the pictures a test puts in it.</summary>
internal sealed class FakeLibrary : IImageLibrary
{
    public Dictionary<string, byte[]> Images { get; } = [];
    public Task<string> AddAsync(Stream untrusted, CancellationToken cancel = default) => throw new NotSupportedException();
    public bool Contains(string key) => Images.ContainsKey(key);
    public Stream OpenRead(string key) => new MemoryStream(Images[key]);
    public bool Remove(string key) => throw new NotSupportedException();
}
