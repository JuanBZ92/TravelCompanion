using System.Buffers.Binary;
using System.IO.Compression;
using TravelCompanion.Api.Models;

namespace TravelCompanion.Api.Services;

// Accept a bounded subset of PNG. Re-encode only validated scanlines so the mobile
// client never receives embedded location data, metadata, animations or extra files.
internal static class PlacePhotoPng
{
    private static ReadOnlySpan<byte> Signature => [137, 80, 78, 71, 13, 10, 26, 10];
    private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(index =>
    {
        uint value = (uint)index;
        for (int i = 0; i < 8; i++)
            value = (value >> 1) ^ ((value & 1) == 1 ? 0xedb88320u : 0u);
        return value;
    }).ToArray();

    public static byte[]? Normalize(ReadOnlySpan<byte> input)
    {
        if (input.Length > PlacePhoto.MaxBytes || !input.StartsWith(Signature)) return null;
        input = input[Signature.Length..];
        ReadOnlySpan<byte> header = default;
        using var compressed = new MemoryStream();
        bool afterData = false;
        while (input.Length >= 12)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(input);
            if (length < 0 || length > input.Length - 12) return null;
            var chunk = input.Slice(4, length + 4);
            if (Crc(chunk) != BinaryPrimitives.ReadUInt32BigEndian(input[(length + 8)..])) return null;
            var type = chunk[..4];
            input = input[(length + 12)..];
            if (header.IsEmpty)
            {
                if (!type.SequenceEqual("IHDR"u8) || length != 13) return null;
                header = chunk[4..];
            }
            else if (type.SequenceEqual("IDAT"u8))
            {
                if (afterData) return null;
                compressed.Write(chunk[4..]);
            }
            else if (type.SequenceEqual("IEND"u8))
                return length == 0 && input.IsEmpty && compressed.Length > 0 ? Encode(header, compressed) : null;
            else
            {
                // Discard ancillary chunks only. Unknown critical chunks are unsafe to ignore.
                if ((type[0] & 32) == 0 || type.SequenceEqual("acTL"u8)) return null;
                afterData = compressed.Length > 0;
            }
        }
        return null;
    }

    private static byte[]? Encode(ReadOnlySpan<byte> header, MemoryStream compressed)
    {
        int width = BinaryPrimitives.ReadInt32BigEndian(header);
        int height = BinaryPrimitives.ReadInt32BigEndian(header[4..]);
        if (width is < 1 or > 4096 || height is < 1 or > 4096 || width * height > 4_000_000
            || header[8] != 8 || header[9] is not (2 or 6) || header[10..].ContainsAnyExcept((byte)0))
            return null;

        compressed.Position = 0;
        using var normalized = new MemoryStream();
        try
        {
            using var decoder = new ZLibStream(compressed, CompressionMode.Decompress, leaveOpen: true);
            using var encoder = new ZLibStream(normalized, CompressionLevel.Optimal, leaveOpen: true);
            var row = new byte[1 + width * (header[9] == 2 ? 3 : 4)];
            for (int y = 0; y < height; y++)
            {
                decoder.ReadExactly(row);
                if (row[0] > 4) return null;
                encoder.Write(row);
                if (normalized.Length > PlacePhoto.MaxBytes) return null;
            }
            if (decoder.ReadByte() != -1) return null;
        }
        catch (InvalidDataException) { return null; }
        catch (EndOfStreamException) { return null; }

        // ZLibStream can report EOF on a truncated trailer. Both streams encode
        // the same rows, so their final four bytes (Adler-32) must match.
        if (compressed.Length < 6 || !compressed.GetBuffer().AsSpan((int)compressed.Length - 4, 4)
            .SequenceEqual(normalized.GetBuffer().AsSpan((int)normalized.Length - 4, 4))) return null;

        int size = checked((int)normalized.Length + Signature.Length + 3 * 12 + header.Length);
        if (size > PlacePhoto.MaxBytes) return null;
        var result = new byte[size];
        Signature.CopyTo(result);
        var remaining = result.AsSpan(Signature.Length);
        WriteChunk(ref remaining, "IHDR"u8, header);
        WriteChunk(ref remaining, "IDAT"u8, normalized.GetBuffer().AsSpan(0, (int)normalized.Length));
        WriteChunk(ref remaining, "IEND"u8, []);
        return result;
    }

    private static void WriteChunk(ref Span<byte> destination, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        BinaryPrimitives.WriteInt32BigEndian(destination, data.Length);
        type.CopyTo(destination[4..]);
        data.CopyTo(destination[8..]);
        BinaryPrimitives.WriteUInt32BigEndian(destination[(data.Length + 8)..], Crc(destination.Slice(4, data.Length + 4)));
        destination = destination[(data.Length + 12)..];
    }

    private static uint Crc(ReadOnlySpan<byte> bytes)
    {
        uint crc = uint.MaxValue;
        foreach (byte value in bytes) crc = CrcTable[(byte)(crc ^ value)] ^ (crc >> 8);
        return ~crc;
    }
}
