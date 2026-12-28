using Playtest.Core.Images;
using SkiaSharp;

// Opens one untrusted image in its own process, so a malicious file cannot take the app down.
// The image arrives on standard input and a freshly drawn PNG leaves on standard output.
// It takes no file names, so it cannot be pointed at anything on disk.
// Exit codes: 0 clean, 2 not an image, 3 too many pixels, 4 damaged.

if (args is not [var maxSide, var maxPixels])
    return 1;
var limits = new ImageLimits { MaxSidePixels = int.Parse(maxSide), MaxPixels = long.Parse(maxPixels) };

using var buffer = new MemoryStream();
using (var input = Console.OpenStandardInput())
    input.CopyTo(buffer);

var bytes = buffer.ToArray();
if (ImageHeader.TryRead(bytes) is not { } header)
    return 2;

using var data = SKData.CreateCopy(bytes);
using var codec = SKCodec.Create(data);
if (codec is null)
    return 4;

// The decoder must agree with what the header claimed, or one of them is being lied to.
var expected = header.Kind switch
{
    ImageKind.Png => SKEncodedImageFormat.Png,
    ImageKind.Jpeg => SKEncodedImageFormat.Jpeg,
    _ => SKEncodedImageFormat.Webp,
};
if (codec.EncodedFormat != expected || codec.Info.Width != header.Width || codec.Info.Height != header.Height)
    return 4;
if (!limits.Allows(header.Width, header.Height))
    return 3;

using var srgb = SKColorSpace.CreateSrgb();
var info = new SKImageInfo(header.Width, header.Height, SKColorType.Rgba8888, SKAlphaType.Premul, srgb);
using var decoded = new SKBitmap(info);
if (codec.GetPixels(info, decoded.GetPixels()) != SKCodecResult.Success)
    return 4; // includes files that stop early

using var upright = Upright(decoded, codec.EncodedOrigin);
using var image = SKImage.FromBitmap(upright);
using var png = image.Encode(SKEncodedImageFormat.Png, 100);
if (png is null)
    return 4;

using var output = Console.OpenStandardOutput();
png.SaveTo(output);
return 0;

// Phone photos are often stored sideways with a note saying so. The note is dropped, so apply it now.
static SKBitmap Upright(SKBitmap source, SKEncodedOrigin origin)
{
    var (w, h) = (source.Width, source.Height);
    SKMatrix? matrix = origin switch
    {
        SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
        SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
        SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
        SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
        SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1),
        _ => null,
    };
    if (matrix is not { } m)
        return source.Copy();

    var sideways = (int)origin >= (int)SKEncodedOrigin.LeftTop;
    var result = new SKBitmap(source.Info.WithSize(sideways ? h : w, sideways ? w : h));
    using var canvas = new SKCanvas(result);
    canvas.Clear(SKColors.Transparent);
    canvas.SetMatrix(m);
    canvas.DrawBitmap(source, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest));
    return result;
}
