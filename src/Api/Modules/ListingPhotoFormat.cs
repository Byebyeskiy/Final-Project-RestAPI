namespace Api.Modules;

internal static class ListingPhotoFormat
{
    private const int MaxBytes = 2 * 1024 * 1024;

    public static string? Detect(ReadOnlySpan<byte> content)
    {
        if (content.Length > MaxBytes)
        {
            return null;
        }

        if (content.Length > 4 && content.StartsWith(new byte[] { 0xff, 0xd8, 0xff }) &&
            content[^2] == 0xff && content[^1] == 0xd9)
        {
            return "image/jpeg";
        }

        if (content.Length >= 33 && content.StartsWith(new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a }) &&
            content[12..16].SequenceEqual("IHDR"u8))
        {
            return "image/png";
        }

        if (content.Length >= 20 && content.StartsWith("RIFF"u8) && content[8..15].SequenceEqual("WEBPVP8"u8))
        {
            return "image/webp";
        }

        return null;
    }
}
