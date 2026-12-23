using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;

namespace TravelCompanion.Api.Tests;

public sealed class PlacePhotoPngTests
{
    // Synthetic one-pixel RGB and RGBA files. The metadata variant has the same RGB scanline.
    internal static readonly byte[] Red = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAAD0lEQVR4AQEEAPv/AP8AAAMBAQCNHeWCAAAAAElFTkSuQmCC");
    internal static readonly byte[] Blue = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAEElEQVR4AQEFAPr/AAAA//UC+AH1tLbOlQAAAABJRU5ErkJggg==");
    private static readonly byte[] WithMetadata = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAAC3RFWHRHUFMAcHJpdmF0Zaj+khsAAAAPSURBVHgBAQQA+/8A/wAAAwEBAI0d5YIAAAAASUVORK5CYII=");

    [Fact]
    public void Normalization_preserves_pixels_and_removes_ancillary_chunks()
    {
        var plain = PlacePhotoPng.Normalize(Red);
        Assert.NotNull(plain);
        Assert.Equal(plain, PlacePhotoPng.Normalize(plain));
        Assert.Equal(plain, PlacePhotoPng.Normalize(WithMetadata));
        Assert.NotEqual(plain, PlacePhotoPng.Normalize(Blue));
        Assert.NotNull(PlacePhotoPng.Normalize(Blue));
    }

    [Fact]
    public void Rejects_bad_sizes_chunks_checksums_and_payloads()
    {
        var corrupt = Red.ToArray();
        corrupt[^1] ^= 1;
        var malformedLength = Red.ToArray();
        malformedLength[8] = 0xff;
        Assert.Null(PlacePhotoPng.Normalize(corrupt));
        Assert.Null(PlacePhotoPng.Normalize(malformedLength));
        Assert.Null(PlacePhotoPng.Normalize([.. Red, 0]));
        Assert.Null(PlacePhotoPng.Normalize(Red.AsSpan(0, Red.Length - 1)));
        Assert.Null(PlacePhotoPng.Normalize([.. Red, .. new byte[PlacePhoto.MaxBytes]]));
        Assert.Null(PlacePhotoPng.Normalize("<svg />"u8));
    }

    // These have valid chunk checksums, including malformed IDAT payloads.
    [Theory]
    [InlineData("iVBORw0KGgoAAAANSUhEUgAAH0AAAAABCAIAAADcAQ9NAAAAD0lEQVR4AQEEAPv/AP8AAAMBAQCNHeWCAAAAAElFTkSuQmCC")] // width
    [InlineData("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAAD0lEQVR4AQEEAPv/BwMGCQA+ABomtPgiAAAAAElFTkSuQmCC")] // invalid filter
    [InlineData("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAACUlEQVR4AQEEAPv/AP/Z+tNkAAAAAElFTkSuQmCC")] // incomplete row
    [InlineData("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADUlEQVR4AQEEAPv/AP8AAAMBV7k0MwAAAABJRU5ErkJggg==")] // truncated zlib trailer
    [InlineData("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAAEUlEQVR4AQEGAPn/AP//////DvcE/Iz/XFYAAAAASUVORK5CYII=")] // extra decoded bytes
    [InlineData("iVBORw0KGgoAAAANSUhEUgAAAAEAAAACCAIAAAAW4yFwAAAAD0lEQVR4AQEEAPv/AP8AAAMBAQCNHeWCAAAAAElFTkSuQmCC")] // missing row
    public void Rejects_invalid_dimensions_or_decoded_data(string encoded)
    {
        Assert.Null(PlacePhotoPng.Normalize(Convert.FromBase64String(encoded)));
    }
}
