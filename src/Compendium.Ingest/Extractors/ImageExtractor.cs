using System.Buffers.Binary;

namespace Compendium.Ingest.Extractors;

// One record per image, recognized by its bytes rather than its extension. Without a describer the concept records
// the format and size; with one, its description is the concept's text.
public sealed class ImageExtractor(IImageDescriber? describer = null) : IDocumentExtractor
{
    public IReadOnlyList<ExtractedRecord> Extract(string filePath)
    {
        var bytes = File.ReadAllBytes(filePath);
        var mediaType = MediaType(bytes)
            ?? throw new InvalidDataException("Not a PNG, JPEG, GIF or WebP image, whatever its extension says.");
        var format = mediaType["image/".Length..].ToUpperInvariant();
        var size = Size(bytes);

        var metadata = new Dictionary<string, string> { ["image_format"] = format };
        if (size is { } s)
        {
            metadata["width"] = s.Width.ToString();
            metadata["height"] = s.Height.ToString();
        }

        var summary = size is { } d ? $"{format} image, {d.Width}×{d.Height}." : $"{format} image.";
        string text;
        if (describer is null)
        {
            text = summary + " No description yet: ingest with image descriptions on, or write one.";
        }
        else if (bytes.Length > describer.MaxBytes)
        {
            text = summary + $" Too large to describe: the limit is {describer.MaxBytes / 1024 / 1024} MB.";
        }
        else
        {
            text = describer.Describe(bytes, mediaType, Path.GetFileName(filePath)).Trim();
            metadata["described_by"] = describer.Name;
        }

        return [new ExtractedRecord(Path.GetFileNameWithoutExtension(filePath), text, metadata)];
    }

    /// <summary>The media type from the leading bytes, or null for anything but PNG, JPEG, GIF and WebP.</summary>
    public static string? MediaType(ReadOnlySpan<byte> b)
    {
        if (b.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) return "image/png";
        if (b.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF])) return "image/jpeg";
        if (b.StartsWith("GIF87a"u8) || b.StartsWith("GIF89a"u8)) return "image/gif";
        if (b.Length >= 12 && b.StartsWith("RIFF"u8) && b[8..12].SequenceEqual("WEBP"u8)) return "image/webp";
        return null;
    }

    // Width and height from the header, without decoding the image. Ported from fuseraft-cli's inspect_file.
    internal static (int Width, int Height)? Size(byte[] bytes)
    {
        var b = bytes.AsSpan();
        if (b.Length >= 24 && b.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]))
            return (BinaryPrimitives.ReadInt32BigEndian(b[16..]), BinaryPrimitives.ReadInt32BigEndian(b[20..]));
        if (b.Length >= 10 && b.StartsWith("GIF8"u8))
            return (BinaryPrimitives.ReadUInt16LittleEndian(b[6..]), BinaryPrimitives.ReadUInt16LittleEndian(b[8..]));
        if (b.Length >= 30 && b.StartsWith("RIFF"u8) && b[8..12].SequenceEqual("WEBP"u8))
        {
            var chunk = b[12..16];
            if (chunk.SequenceEqual("VP8X"u8))
                return (1 + (b[24] | b[25] << 8 | b[26] << 16), 1 + (b[27] | b[28] << 8 | b[29] << 16));
            if (chunk.SequenceEqual("VP8 "u8))
                return (BinaryPrimitives.ReadUInt16LittleEndian(b[26..]) & 0x3FFF, BinaryPrimitives.ReadUInt16LittleEndian(b[28..]) & 0x3FFF);
            if (chunk.SequenceEqual("VP8L"u8))
            {
                var bits = BinaryPrimitives.ReadUInt32LittleEndian(b[21..]);
                return ((int)(bits & 0x3FFF) + 1, (int)((bits >> 14) & 0x3FFF) + 1);
            }

            return null;
        }

        return b.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8]) ? JpegSize(b) : null;
    }

    // The frame header (an SOFn marker) can come after any amount of metadata, so the markers are walked to it.
    private static (int, int)? JpegSize(ReadOnlySpan<byte> b)
    {
        var i = 2;
        while (i < b.Length)
        {
            if (b[i] != 0xFF) return null;
            while (i < b.Length && b[i] == 0xFF) i++;
            if (i >= b.Length) return null;
            var marker = b[i++];
            if (marker is 0xD8 or 0x01 or (>= 0xD0 and <= 0xD7)) continue;
            if (i + 2 > b.Length) return null;
            var length = BinaryPrimitives.ReadUInt16BigEndian(b[i..]);
            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
            {
                if (i + 7 > b.Length) return null;
                return (BinaryPrimitives.ReadUInt16BigEndian(b[(i + 5)..]), BinaryPrimitives.ReadUInt16BigEndian(b[(i + 3)..]));
            }

            if (length < 2) return null;
            i += length;
        }

        return null;
    }
}
