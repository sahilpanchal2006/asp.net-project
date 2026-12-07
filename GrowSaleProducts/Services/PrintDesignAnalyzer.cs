using System.Text.Json;
using GrowSaleProducts.Models;
using Microsoft.Extensions.Options;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using SkiaSharp;

namespace GrowSaleProducts.Services;

// Measures an uploaded design against the job it is meant for. Everything here comes from the
// file's real pixels or PDF structure. Colour profile (CMYK) is deliberately not judged: it is not
// analysed, so the report says so rather than guessing.
public class PrintDesignAnalyzer(IOptions<PrintCheckerOptions> options)
{
    private readonly PrintCheckerOptions settings = options.Value;
    private const int AnalysisLongSide = 1024;

    public record DesignImageFinding(double? LowestImageDpi, int ImageCount);

    public class AnalysisResult
    {
        public int? Width { get; set; }
        public int? Height { get; set; }
        public int? PageCount { get; set; }
        public double? EffectiveDpi { get; set; }
        public double? AspectRatio { get; set; }
        public double? RequiredAspectRatio { get; set; }
        public double? AspectDifferencePercent { get; set; }
        public double? SharpnessScore { get; set; }
        public bool? HasTransparency { get; set; }
        public List<AnalysisCheck> Checks { get; } = [];
        public string? FatalError { get; set; }
    }

    public AnalysisResult Analyze(string filePath, string format, PrintProfile profile, double widthInches, double heightInches, DesignImageFinding? editorImages = null)
    {
        var result = new AnalysisResult { RequiredAspectRatio = Round(widthInches / heightInches) };
        AddFormatCheck(result, format, profile);
        if (format == UploadInspector.Pdf) AnalyzePdf(result, filePath, profile, widthInches, heightInches);
        else AnalyzeImage(result, filePath, profile, widthInches, heightInches, editorImages);
        result.Checks.Add(new AnalysisCheck
        {
            Group = "Colour",
            Name = "Colour profile",
            Status = CheckStatuses.Info,
            Message = "Colour profile (RGB or CMYK) is not analysed by this tool. Our team confirms colours on your proof before printing."
        });
        return result;
    }

    public static string Overall(IEnumerable<AnalysisCheck> checks)
    {
        var list = checks.ToList();
        if (list.Any(x => x.Status == CheckStatuses.Fail)) return AnalysisStatuses.NotRecommended;
        return list.Any(x => x.Status == CheckStatuses.Warn) ? AnalysisStatuses.NeedsAttention : AnalysisStatuses.PrintReady;
    }

    // Reads the images out of a Design Studio file, because a text-only design prints sharply at any
    // size and only its photos can be too small. DPI = canvas units per inch / the image's scale.
    public static DesignImageFinding InspectDesignJson(string? designJson, double logicalPerInch)
    {
        if (string.IsNullOrWhiteSpace(designJson)) return new DesignImageFinding(null, 0);
        double? lowest = null;
        var count = 0;

        void Walk(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in element.EnumerateArray()) Walk(item);
                return;
            }
            if (element.ValueKind != JsonValueKind.Object) return;
            if (element.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String && type.GetString() == "image")
            {
                var scaleX = element.TryGetProperty("scaleX", out var sx) && sx.TryGetDouble(out var x) ? Math.Abs(x) : 1;
                var scaleY = element.TryGetProperty("scaleY", out var sy) && sy.TryGetDouble(out var y) ? Math.Abs(y) : 1;
                var scale = Math.Max(Math.Max(scaleX, scaleY), 0.0001);
                var dpi = logicalPerInch / scale;
                lowest = lowest is null ? dpi : Math.Min(lowest.Value, dpi);
                count++;
            }
            foreach (var property in element.EnumerateObject())
                if (property.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array) Walk(property.Value);
        }

        try
        {
            using var document = JsonDocument.Parse(designJson);
            Walk(document.RootElement);
        }
        catch (JsonException)
        {
            return new DesignImageFinding(null, 0);
        }
        return new DesignImageFinding(lowest is null ? null : Math.Round(lowest.Value, 1), count);
    }

    private void AddFormatCheck(AnalysisResult result, string format, PrintProfile profile)
    {
        var label = format == UploadInspector.Jpeg ? "JPG" : format;
        var check = new AnalysisCheck { Group = "File format", Name = "File format", Status = CheckStatuses.Pass, Message = $"{label} is a supported format." };
        if (profile.DiscouragedFormats.Contains(format))
        {
            check.Status = CheckStatuses.Warn;
            check.Message = $"{label} is supported, but it is not ideal for {profile.Name}.";
            check.Recommendation = profile.FormatAdvice ?? "Ask us which file type suits this job best.";
        }
        else if (profile.PreferredFormats.Contains(format))
        {
            check.Message = $"{label} is a good choice for {profile.Name}.";
        }
        result.Checks.Add(check);
    }

    private void AddResolutionCheck(AnalysisResult result, double? dpi, PrintProfile profile, string subject)
    {
        if (dpi is null) return;
        var check = new AnalysisCheck { Group = "Resolution", Name = "Effective DPI" };
        var rounded = Math.Round(dpi.Value);
        if (dpi >= profile.RecommendedDpi)
        {
            check.Status = CheckStatuses.Pass;
            check.Message = $"{subject} about {rounded:0} DPI at this size. {profile.Name} needs {profile.RecommendedDpi} DPI.";
        }
        else if (dpi >= profile.MinimumDpi)
        {
            check.Status = CheckStatuses.Warn;
            check.Message = $"{subject} about {rounded:0} DPI at this size. That is usable but below the {profile.RecommendedDpi} DPI we recommend for {profile.Name}.";
            check.Recommendation = "Use a larger original if you have one, for the sharpest result.";
        }
        else
        {
            check.Status = CheckStatuses.Fail;
            check.Message = $"Resolution is too low: {subject.ToLowerInvariant()} about {rounded:0} DPI at this size, and {profile.Name} needs at least {profile.MinimumDpi} DPI. The image may appear pixelated.";
            check.Recommendation = "Upload a higher-resolution image before submitting your printing request.";
        }
        result.Checks.Add(check);
    }

    private void AddAspectCheck(AnalysisResult result, double actual, double required, double widthInches, double heightInches, double bleedMm)
    {
        result.AspectRatio = Round(actual);
        // A correctly prepared file is the print size plus bleed, so its proportions differ slightly on purpose.
        var withBleed = (widthInches * 25.4 + 2 * bleedMm) / (heightInches * 25.4 + 2 * bleedMm);
        var difference = Math.Abs(actual - required) / required * 100;
        var bleedDifference = Math.Abs(actual - withBleed) / withBleed * 100;
        var matchesBleed = bleedDifference < difference && bleedDifference <= settings.AspectWarningPercent;
        result.AspectDifferencePercent = Math.Round(matchesBleed ? bleedDifference : difference, 1);
        var check = new AnalysisCheck { Group = "Dimensions", Name = "Aspect ratio" };
        var ratios = $"Your file is {actual:0.###}:1 and the print is {required:0.###}:1, a difference of {difference:0.#}%.";
        if (matchesBleed)
        {
            check.Status = CheckStatuses.Pass;
            check.Message = $"Your file is {actual:0.###}:1, which fits the print size plus {bleedMm:0.#} mm bleed.";
        }
        else if (difference <= settings.AspectWarningPercent)
        {
            check.Status = CheckStatuses.Pass;
            check.Message = $"{ratios} It fits the print size.";
        }
        else
        {
            var cropPercent = (1 - Math.Min(actual / required, required / actual)) * 100;
            check.Status = difference > settings.AspectFailPercent ? CheckStatuses.Fail : CheckStatuses.Warn;
            check.Message = $"{ratios} About {cropPercent:0}% would be cropped, or the design stretched, to fill the print.";
            var rotated = Math.Abs(actual - heightInches / widthInches) / (heightInches / widthInches) * 100;
            check.Recommendation = rotated <= settings.AspectWarningPercent
                ? "Your file matches this size turned sideways. Check the width and height, or rotate the design."
                : "Resize the artwork to the print's proportions, or change the print size.";
        }
        result.Checks.Add(check);
    }

    private void AnalyzeImage(AnalysisResult result, string filePath, PrintProfile profile, double widthInches, double heightInches, DesignImageFinding? editorImages)
    {
        using var codec = SKCodec.Create(filePath);
        if (codec is null)
        {
            result.FatalError = "This image could not be read. It may be damaged, so please save it again and retry.";
            return;
        }

        var info = codec.Info;
        if ((long)info.Width * info.Height > settings.MaxImagePixels)
        {
            result.FatalError = $"This image is too large to analyse (over {settings.MaxImagePixels / 1_000_000} megapixels). Please upload a smaller copy.";
            return;
        }
        result.Width = info.Width;
        result.Height = info.Height;

        using var bitmap = SKBitmap.Decode(codec);
        if (bitmap is null)
        {
            result.FatalError = "This image could not be read. It may be damaged, so please save it again and retry.";
            return;
        }

        var horizontal = info.Width / widthInches;
        var vertical = info.Height / heightInches;
        var pixelDpi = Math.Min(horizontal, vertical);

        if (editorImages is { ImageCount: > 0 })
        {
            result.EffectiveDpi = editorImages.LowestImageDpi;
            AddResolutionCheck(result, editorImages.LowestImageDpi, profile, "Your lowest-resolution image prints at");
        }
        else if (editorImages is not null)
        {
            result.EffectiveDpi = Math.Round(pixelDpi, 1);
            result.Checks.Add(new AnalysisCheck { Group = "Resolution", Name = "Effective DPI", Status = CheckStatuses.Pass, Message = "This design uses only text and shapes, which we render at print resolution." });
        }
        else
        {
            result.EffectiveDpi = Math.Round(pixelDpi, 1);
            AddResolutionCheck(result, pixelDpi, profile, "This file prints at");
        }

        AddAspectCheck(result, (double)info.Width / info.Height, widthInches / heightInches, widthInches, heightInches, profile.BleedMm);

        var longSide = Math.Max(info.Width, info.Height);
        if (longSide < settings.MinimumLongSidePixels)
        {
            result.Checks.Add(new AnalysisCheck
            {
                Group = "Image quality",
                Name = "Image size",
                Status = CheckStatuses.Fail,
                Message = $"This image is extremely small ({info.Width} × {info.Height} px).",
                Recommendation = "Use the original artwork rather than a copy from a website or a messaging app."
            });
        }

        using var small = Downscale(bitmap);
        var gray = ToGray(small);
        var width = small.Width;
        var height = small.Height;

        AddSharpnessCheck(result, gray, width, height, editorImages is not null);
        AddTransparencyCheck(result, bitmap, info, profile);
        AddEdgeChecks(result, gray, width, height, profile, widthInches, heightInches, editorImages is not null);
    }

    private static SKBitmap Downscale(SKBitmap source)
    {
        var scale = Math.Min(1.0, (double)AnalysisLongSide / Math.Max(source.Width, source.Height));
        var info = new SKImageInfo(Math.Max(1, (int)(source.Width * scale)), Math.Max(1, (int)(source.Height * scale)), SKColorType.Rgba8888, SKAlphaType.Unpremul);
        // A box-style average keeps blur measurements comparable between large and small files.
        return source.Resize(info, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear)) ?? source.Copy(SKColorType.Rgba8888);
    }

    private static double[] ToGray(SKBitmap bitmap)
    {
        var gray = new double[bitmap.Width * bitmap.Height];
        var pixels = bitmap.Pixels;
        for (var i = 0; i < gray.Length; i++)
        {
            var pixel = pixels[i];
            // See-through pixels are judged as they would look on white paper.
            var alpha = pixel.Alpha / 255.0;
            gray[i] = (0.299 * pixel.Red + 0.587 * pixel.Green + 0.114 * pixel.Blue) * alpha + 255 * (1 - alpha);
        }
        return gray;
    }

    // Variance of the Laplacian, tile by tile. Plain backgrounds have almost no detail however sharp the
    // file is, so the score comes from the sharpest tenth of tiles rather than an average of the whole image.
    // Blur and a blank design both score low; overall contrast tells them apart, since a blurred image keeps its tones.
    private void AddSharpnessCheck(AnalysisResult result, double[] gray, int width, int height, bool fromEditor)
    {
        if (width < 16 || height < 16) return;
        const int tile = 32;
        var scores = new List<double>();
        for (var top = 1; top + tile < height - 1; top += tile)
        {
            for (var left = 1; left + tile < width - 1; left += tile)
            {
                double sum = 0, squares = 0;
                for (var y = top; y < top + tile; y++)
                {
                    for (var x = left; x < left + tile; x++)
                    {
                        var index = y * width + x;
                        var laplacian = gray[index - 1] + gray[index + 1] + gray[index - width] + gray[index + width] - 4 * gray[index];
                        sum += laplacian;
                        squares += laplacian * laplacian;
                    }
                }
                var count = tile * tile;
                scores.Add(squares / count - sum / count * (sum / count));
            }
        }
        if (scores.Count == 0) return;

        scores.Sort();
        var score = Math.Round(scores[(int)(scores.Count * 0.9)], 1);
        result.SharpnessScore = score;

        var check = new AnalysisCheck { Group = "Image quality", Name = "Sharpness" };
        var mean = gray.Average();
        var contrast = Math.Sqrt(gray.Average(value => (value - mean) * (value - mean)));
        if (contrast < settings.FlatContrast)
        {
            check.Status = CheckStatuses.Info;
            check.Message = "This design has too little fine detail to judge sharpness reliably.";
        }
        else if (fromEditor || score >= settings.BlurWarningScore)
        {
            check.Status = CheckStatuses.Pass;
            check.Message = "No obvious blur was detected.";
        }
        else if (score >= settings.BlurFailScore)
        {
            check.Status = CheckStatuses.Warn;
            check.Message = "This image looks a little soft. It may be slightly out of focus or enlarged.";
            check.Recommendation = "Check the image at full size, and use a sharper original if you have one.";
        }
        else
        {
            check.Status = CheckStatuses.Warn;
            check.Message = "This image looks blurry. Fine details and small text may not print clearly.";
            check.Recommendation = "Use a sharper original. Enlarging a small image does not add detail.";
        }
        result.Checks.Add(check);
    }

    private static void AddTransparencyCheck(AnalysisResult result, SKBitmap bitmap, SKImageInfo info, PrintProfile profile)
    {
        var mayHaveAlpha = info.AlphaType != SKAlphaType.Opaque;
        var transparent = false;
        if (mayHaveAlpha)
        {
            // Sampling is enough: a transparent background covers a large area.
            var stepX = Math.Max(1, bitmap.Width / 400);
            var stepY = Math.Max(1, bitmap.Height / 400);
            for (var y = 0; y < bitmap.Height && !transparent; y += stepY)
                for (var x = 0; x < bitmap.Width && !transparent; x += stepX)
                    transparent = bitmap.GetPixel(x, y).Alpha < 250;
        }
        result.HasTransparency = transparent;

        var check = new AnalysisCheck { Group = "Image quality", Name = "Transparency" };
        if (!transparent)
        {
            check.Status = CheckStatuses.Pass;
            check.Message = "No transparent areas were found.";
        }
        else if (profile.TransparencyMatters)
        {
            check.Status = CheckStatuses.Warn;
            check.Message = "This file has transparent areas. They print as bare material, or white, unless a background is added.";
            check.Recommendation = "Add a background, or tell us if the transparent areas are intentional.";
        }
        else
        {
            check.Status = CheckStatuses.Info;
            check.Message = "This file has transparent areas, which is normal for this kind of print.";
        }
        result.Checks.Add(check);
    }

    // Heuristic: finds strong edges (text, logos) inside the zone the cutter can reach.
    private void AddEdgeChecks(AnalysisResult result, double[] gray, int width, int height, PrintProfile profile, double widthInches, double heightInches, bool fromEditor)
    {
        var widthMm = widthInches * 25.4;
        var heightMm = heightInches * 25.4;

        if (profile.SafeMarginMm > 0)
        {
            var marginX = Math.Max(2, (int)(width * profile.SafeMarginMm / widthMm));
            var marginY = Math.Max(2, (int)(height * profile.SafeMarginMm / heightMm));
            var sides = new List<string>();
            if (EdgeShare(gray, width, height, 1, 1, marginX, height - 1) > settings.EdgeContentShare) sides.Add("left");
            if (EdgeShare(gray, width, height, width - marginX, 1, width - 1, height - 1) > settings.EdgeContentShare) sides.Add("right");
            if (EdgeShare(gray, width, height, 1, 1, width - 1, marginY) > settings.EdgeContentShare) sides.Add("top");
            if (EdgeShare(gray, width, height, 1, height - marginY, width - 1, height - 1) > settings.EdgeContentShare) sides.Add("bottom");

            result.Checks.Add(sides.Count == 0
                ? new AnalysisCheck { Group = "Print safety", Name = "Safe margin", Status = CheckStatuses.Pass, Message = $"No detailed content was found within {profile.SafeMarginMm:0.#} mm of the edges." }
                : new AnalysisCheck
                {
                    Group = "Print safety",
                    Name = "Safe margin",
                    Status = CheckStatuses.Warn,
                    Message = $"Important content may be too close to the {string.Join(", ", sides)} edge{(sides.Count > 1 ? "s" : "")}, within {profile.SafeMarginMm:0.#} mm of the cut.",
                    Recommendation = $"Keep text and logos at least {profile.SafeMarginMm:0.#} mm inside the edges so they are not trimmed."
                });
        }

        // A Design Studio file is exactly the print size, so asking the customer for bleed would be a warning they cannot act on.
        if (profile.BleedMm > 0 && fromEditor)
        {
            result.Checks.Add(new AnalysisCheck { Group = "Print safety", Name = "Bleed", Status = CheckStatuses.Info, Message = $"Studio designs are exported at the print size without bleed. Our team prepares {profile.BleedMm:0.#} mm of bleed on your proof." });
        }
        else if (profile.BleedMm > 0)
        {
            var bleedWidth = widthMm + 2 * profile.BleedMm;
            var bleedHeight = heightMm + 2 * profile.BleedMm;
            var bleedRatio = bleedWidth / bleedHeight;
            var actual = (double)width / height;
            var toBleed = Math.Abs(actual - bleedRatio);
            var toTrim = Math.Abs(actual - widthMm / heightMm);
            var distinguishable = Math.Abs(bleedRatio - widthMm / heightMm) > 0.002;
            var closeToBleed = toBleed / bleedRatio * 100 <= settings.AspectWarningPercent;

            // Measuring pixels cannot tell a bleed from the design itself, so the wording stays cautious.
            result.Checks.Add(distinguishable && closeToBleed && toBleed < toTrim
                ? new AnalysisCheck { Group = "Print safety", Name = "Bleed", Status = CheckStatuses.Pass, Message = $"The file's proportions match the print size plus {profile.BleedMm:0.#} mm bleed." }
                : new AnalysisCheck
                {
                    Group = "Print safety",
                    Name = "Bleed",
                    Status = CheckStatuses.Warn,
                    Message = $"We could not confirm {profile.BleedMm:0.#} mm of bleed. Colours or images reaching the edge may show a thin white line after cutting.",
                    Recommendation = $"Extend backgrounds {profile.BleedMm:0.#} mm past every edge, making the file {bleedWidth:0.#} × {bleedHeight:0.#} mm."
                });
        }
    }

    private static double EdgeShare(double[] gray, int width, int height, int left, int top, int right, int bottom)
    {
        const double strongEdge = 60;
        int strong = 0, total = 0;
        for (var y = Math.Max(1, top); y < Math.Min(height - 1, bottom); y++)
        {
            for (var x = Math.Max(1, left); x < Math.Min(width - 1, right); x++)
            {
                var index = y * width + x;
                var gx = gray[index + 1] - gray[index - 1];
                var gy = gray[index + width] - gray[index - width];
                if (Math.Abs(gx) + Math.Abs(gy) > strongEdge) strong++;
                total++;
            }
        }
        return total == 0 ? 0 : (double)strong / total;
    }

    private void AnalyzePdf(AnalysisResult result, string filePath, PrintProfile profile, double widthInches, double heightInches)
    {
        PdfDocument document;
        try
        {
            document = PdfReader.Open(filePath, PdfDocumentOpenMode.Import);
        }
        catch (Exception exception) when (exception is PdfReaderException or InvalidOperationException or NotSupportedException or FormatException or IOException)
        {
            result.FatalError = "This PDF could not be read. It may be damaged or password protected, so please save an unprotected copy and retry.";
            return;
        }

        using (document)
        {
            result.PageCount = document.PageCount;
            if (document.PageCount == 0)
            {
                result.FatalError = "This PDF has no pages.";
                return;
            }

            var page = document.Pages[0];
            var pageWidthInches = page.Width.Point / 72;
            var pageHeightInches = page.Height.Point / 72;
            result.Width = (int)Math.Round(page.Width.Point);
            result.Height = (int)Math.Round(page.Height.Point);

            var largest = LargestEmbeddedImage(page);
            if (largest is null)
            {
                result.Checks.Add(new AnalysisCheck { Group = "Resolution", Name = "Effective DPI", Status = CheckStatuses.Pass, Message = "The first page has no embedded images. Vector text and shapes print sharply at any size." });
            }
            else
            {
                var dpi = Math.Min(largest.Value.Width / widthInches, largest.Value.Height / heightInches);
                result.EffectiveDpi = Math.Round(dpi, 1);
                AddResolutionCheck(result, dpi, profile, $"The largest embedded image ({largest.Value.Width} × {largest.Value.Height} px), if it fills the page, prints at");
            }

            AddAspectCheck(result, pageWidthInches / pageHeightInches, widthInches / heightInches, widthInches, heightInches, profile.BleedMm);

            var sizeDifference = Math.Abs(pageWidthInches - widthInches) / widthInches * 100;
            if (sizeDifference > 5 && Math.Abs(pageHeightInches - heightInches) / heightInches * 100 > 5)
            {
                result.Checks.Add(new AnalysisCheck
                {
                    Group = "Dimensions",
                    Name = "Page size",
                    Status = CheckStatuses.Info,
                    Message = $"The PDF page is {pageWidthInches * 25.4:0} × {pageHeightInches * 25.4:0} mm and will be scaled to your print size."
                });
            }

            if (document.PageCount > 1)
                result.Checks.Add(new AnalysisCheck { Group = "File format", Name = "Pages", Status = CheckStatuses.Info, Message = $"This PDF has {document.PageCount} pages. Only the first page was measured." });

            if (profile.BleedMm > 0)
            {
                var hasBleed = page.Elements.ContainsKey("/TrimBox") && page.Elements.ContainsKey("/BleedBox");
                result.Checks.Add(hasBleed
                    ? new AnalysisCheck { Group = "Print safety", Name = "Bleed", Status = CheckStatuses.Pass, Message = "This PDF defines trim and bleed boxes." }
                    : new AnalysisCheck
                    {
                        Group = "Print safety",
                        Name = "Bleed",
                        Status = CheckStatuses.Warn,
                        Message = $"This PDF does not define trim and bleed boxes, so {profile.BleedMm:0.#} mm of bleed could not be confirmed.",
                        Recommendation = $"Export the PDF with {profile.BleedMm:0.#} mm bleed and crop marks if your design software offers it."
                    });
            }

            result.Checks.Add(new AnalysisCheck { Group = "Image quality", Name = "PDF contents", Status = CheckStatuses.Info, Message = "Blur, transparency and content near the edges are measured on image files only, so they were not checked for this PDF. Our team reviews it before printing." });
        }
    }

    private static (int Width, int Height)? LargestEmbeddedImage(PdfPage page)
    {
        var xObjects = page.Resources?.Elements.GetDictionary("/XObject");
        if (xObjects is null) return null;
        (int Width, int Height)? largest = null;
        foreach (var key in xObjects.Elements.Keys)
        {
            var item = xObjects.Elements.GetDictionary(key);
            if (item is null || item.Elements.GetName("/Subtype") != "/Image") continue;
            var width = item.Elements.GetInteger("/Width");
            var height = item.Elements.GetInteger("/Height");
            if (largest is null || (long)width * height > (long)largest.Value.Width * largest.Value.Height) largest = (width, height);
        }
        return largest;
    }

    private static double Round(double value) => Math.Round(value, 3);
}
