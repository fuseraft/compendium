using System.Buffers.Binary;
using Compendium.Ingest.Extractors;

namespace Compendium.Ingest.Tests.Extractors;

public class ImageExtractorTests
{
    public static TheoryData<string, byte[], string, int, int> Images => new()
    {
        { "png", Png(800, 600), "PNG", 800, 600 },
        { "gif", [.. "GIF89a"u8, 0x40, 0x01, 0xF0, 0x00, 0, 0], "GIF", 320, 240 },
        { "jpg", Jpeg(1024, 768), "JPEG", 1024, 768 },
        { "webp", WebpLossless(640, 480), "WEBP", 640, 480 },
    };

    [Theory]
    [MemberData(nameof(Images))]
    public void RecordsFormatAndSizeWithoutADescriber(string ext, byte[] bytes, string format, int width, int height)
    {
        var record = Extract(bytes, $"diagram.{ext}", describer: null);

        Assert.Equal("diagram", record.Title);
        Assert.Equal(format, record.Metadata["image_format"]);
        Assert.Equal(width.ToString(), record.Metadata["width"]);
        Assert.Equal(height.ToString(), record.Metadata["height"]);
        Assert.StartsWith($"{format} image, {width}×{height}. No description yet", record.Text);
        Assert.False(record.Metadata.ContainsKey("described_by"));
    }

    [Fact]
    public void DescriberWritesTheText()
    {
        var describer = new FakeDescriber("An architecture diagram.");

        var record = Extract(Png(10, 10), "arch.png", describer);

        Assert.Equal("An architecture diagram.", record.Text);
        Assert.Equal("model:fake", record.Metadata["described_by"]);
        Assert.Equal(("image/png", "arch.png"), describer.Seen);
    }

    [Fact]
    public void ImageOverTheDescribersLimitIsNotSent()
    {
        var describer = new FakeDescriber("unused") { MaxBytes = 10 };

        var record = Extract(Png(10, 10), "big.png", describer);

        Assert.Contains("Too large to describe", record.Text);
        Assert.Null(describer.Seen);
    }

    [Fact]
    public void FileThatOnlyClaimsToBeAnImageFails()
    {
        var ex = Assert.Throws<InvalidDataException>(() => Extract("not an image"u8.ToArray(), "fake.png", null));

        Assert.Contains("Not a PNG, JPEG, GIF or WebP", ex.Message);
    }

    private static ExtractedRecord Extract(byte[] bytes, string name, IImageDescriber? describer)
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        var path = Path.Combine(dir, name);
        File.WriteAllBytes(path, bytes);
        try
        {
            return Assert.Single(new ImageExtractor(describer).Extract(path));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    internal static byte[] Png(int width, int height)
    {
        var b = new byte[33];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R' }.CopyTo(b, 0);
        BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(20), height);
        return b;
    }

    // An APP0 segment before the frame header, as real files have.
    private static byte[] Jpeg(int width, int height)
    {
        byte[] b = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, 0x4A, 0x46, 0xFF, 0xC0, 0x00, 0x11, 0x08, 0, 0, 0, 0, 0x03];
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(13), (ushort)height);
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(15), (ushort)width);
        return b;
    }

    private static byte[] WebpLossless(int width, int height)
    {
        var b = new byte[30];
        "RIFF"u8.CopyTo(b);
        "WEBPVP8L"u8.CopyTo(b.AsSpan(8));
        b[20] = 0x2F;
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(21), (uint)(width - 1) | (uint)(height - 1) << 14);
        return b;
    }

    private sealed class FakeDescriber(string text) : IImageDescriber
    {
        public (string MediaType, string FileName)? Seen { get; private set; }

        public string Name => "model:fake";

        public long MaxBytes { get; init; } = 1024 * 1024;

        public string Describe(byte[] image, string mediaType, string fileName)
        {
            Seen = (mediaType, fileName);
            return text;
        }
    }
}
