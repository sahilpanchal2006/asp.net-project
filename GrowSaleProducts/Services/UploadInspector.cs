namespace GrowSaleProducts.Services;

// Decides what a file really is from its first bytes. A renamed .exe fails here whatever its extension says.
public static class UploadInspector
{
    public const string Jpeg = "JPEG";
    public const string Png = "PNG";
    public const string Webp = "WEBP";
    public const string Pdf = "PDF";

    public static readonly string[] ImageFormats = [Jpeg, Png, Webp];
    public static readonly string[] AllFormats = [Jpeg, Png, Webp, Pdf];

    public static string? DetectFormat(ReadOnlySpan<byte> head)
    {
        if (head.Length >= 3 && head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF) return Jpeg;
        if (head.Length >= 8 && head[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return Png;
        if (head.Length >= 12 && head[..4].SequenceEqual("RIFF"u8) && head[8..12].SequenceEqual("WEBP"u8)) return Webp;
        if (head.Length >= 5 && head[..5].SequenceEqual("%PDF-"u8)) return Pdf;
        return null;
    }

    public static string? FormatForExtension(string? fileName) => Path.GetExtension(fileName ?? "").ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => Jpeg,
        ".png" => Png,
        ".webp" => Webp,
        ".pdf" => Pdf,
        _ => null
    };

    public static string ExtensionFor(string format) => format switch
    {
        Jpeg => ".jpg",
        Png => ".png",
        Webp => ".webp",
        _ => ".pdf"
    };

    public static string ContentTypeFor(string format) => format switch
    {
        Jpeg => "image/jpeg",
        Png => "image/png",
        Webp => "image/webp",
        _ => "application/pdf"
    };

    // For pages that have already checked the extension and size: does the file really contain that format?
    public static bool ContentsMatchExtension(IFormFile file)
    {
        var head = new byte[16];
        using var stream = file.OpenReadStream();
        var read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        var actual = DetectFormat(head.AsSpan(0, read));
        return actual is not null && actual == FormatForExtension(file.FileName);
    }

    // The extension must be allowed and the contents must agree with it. Returns the real format.
    public static async Task<(string? Format, string? Error)> InspectAsync(IFormFile? file, string[] allowedFormats, long maxBytes)
    {
        if (file is null || file.Length == 0) return (null, "Please choose a file to upload.");
        var names = allowedFormats.Select(x => x == Jpeg ? "JPG" : x).ToArray();
        var kinds = names.Length == 1 ? names[0] : $"{string.Join(", ", names[..^1])} or {names[^1]}";
        if (file.Length > maxBytes) return (null, $"Files must be {maxBytes / (1024 * 1024)} MB or smaller.");

        var claimed = FormatForExtension(file.FileName);
        if (claimed is null || !allowedFormats.Contains(claimed)) return (null, $"Please upload a {kinds} file.");

        var head = new byte[16];
        await using var stream = file.OpenReadStream();
        var read = await stream.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false);
        var actual = DetectFormat(head.AsSpan(0, read));
        if (actual is null || !allowedFormats.Contains(actual)) return (null, $"This file is not a real {kinds} file, even though its name says it is.");
        if (actual != claimed) return (null, $"This file's name says {claimed} but its contents are {actual}. Please rename it or save it again.");
        return (actual, null);
    }
}
