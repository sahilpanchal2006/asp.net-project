using GrowSaleProducts.Models;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace GrowSaleProducts.Services;

// PDFsharp needs real font files. This looks in the usual places on Windows and Linux hosts.
public sealed class SystemFontResolver : IFontResolver
{
    private static readonly string[] Regular = [@"C:\Windows\Fonts\arial.ttf", "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf", "/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf"];
    private static readonly string[] Bold = [@"C:\Windows\Fonts\arialbd.ttf", "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf", "/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf"];

    public FontResolverInfo ResolveTypeface(string familyName, bool isBold, bool isItalic) => new(isBold ? "report-bold" : "report-regular");

    public byte[]? GetFont(string faceName)
    {
        var path = (faceName == "report-bold" ? Bold : Regular).FirstOrDefault(File.Exists);
        return path is null ? null : File.ReadAllBytes(path);
    }
}

public static class AnalysisReportPdf
{
    private const double Margin = 48;
    private static readonly XColor Ink = XColor.FromArgb(0x16, 0x16, 0x16);
    private static readonly XColor Muted = XColor.FromArgb(0x51, 0x4B, 0x41);
    private static readonly XColor Magenta = XColor.FromArgb(0xC8, 0x28, 0x1C);
    private static readonly XColor Line = XColor.FromArgb(0x16, 0x16, 0x16);

    static AnalysisReportPdf()
    {
        GlobalFontSettings.FontResolver ??= new SystemFontResolver();
    }

    public static byte[] Build(DesignAnalysis analysis, string businessName, string? businessContact)
    {
        using var document = new PdfDocument();
        document.Info.Title = $"Print design analysis {analysis.Id}";
        var writer = new PageWriter(document);

        writer.Text(businessName, 11, true, Muted);
        writer.Text("Print Design Analysis Report", 20, true, Ink);
        writer.Gap(6);
        writer.StatusBar(analysis.AnalysisStatus);
        writer.Gap(14);

        writer.Heading("Uploaded design");
        writer.Row("File name", analysis.OriginalFileName);
        writer.Row("File format", analysis.FileFormat == UploadInspector.Jpeg ? "JPG" : analysis.FileFormat);
        writer.Row("File size", $"{analysis.FileSize / 1024.0 / 1024.0:0.##} MB");
        if (analysis.ImageWidth.HasValue)
            writer.Row(analysis.FileFormat == UploadInspector.Pdf ? "Page size" : "Image dimensions", analysis.FileFormat == UploadInspector.Pdf
                ? $"{analysis.ImageWidth} × {analysis.ImageHeight} pt"
                : $"{analysis.ImageWidth} × {analysis.ImageHeight} px");
        if (analysis.PageCount.HasValue) writer.Row("Pages", analysis.PageCount.Value.ToString());

        writer.Heading("Printing specifications");
        if (analysis.ServiceCategory is not null) writer.Row("Printing category", analysis.ServiceCategory.Name);
        if (analysis.ServiceItem is not null) writer.Row("Product or service", analysis.ServiceItem.Title);
        writer.Row("Printing type", analysis.PrintTypeName);
        writer.Row("Final print size", $"{analysis.PrintWidth:0.##} × {analysis.PrintHeight:0.##} {DesignUnits.Label(analysis.Unit)}");
        if (!string.IsNullOrWhiteSpace(analysis.Material)) writer.Row("Material", analysis.Material);
        if (analysis.Quantity.HasValue) writer.Row("Quantity", analysis.Quantity.Value.ToString("N0"));

        writer.Heading("Analysis results");
        writer.Row("Effective DPI", analysis.EffectiveDpi.HasValue ? $"Approximately {analysis.EffectiveDpi:0} DPI" : "Not applicable");
        writer.Row("DPI recommended for this job", $"{analysis.RecommendedDpi} DPI (minimum {analysis.MinimumDpi})");
        if (analysis.AspectRatio.HasValue)
            writer.Row("Aspect ratio", $"{analysis.AspectRatio:0.###}:1 (print needs {analysis.RequiredAspectRatio:0.###}:1, difference {analysis.AspectDifferencePercent:0.#}%)");
        foreach (var check in DesignAnalysisService.ChecksOf(analysis))
            writer.Paragraph($"{check.Name}: {check.Message}", check.Status switch
            {
                CheckStatuses.Fail => XColor.FromArgb(0xB9, 0x1C, 0x1C),
                CheckStatuses.Warn => XColor.FromArgb(0xB4, 0x53, 0x09),
                CheckStatuses.Pass => XColor.FromArgb(0x15, 0x80, 0x3D),
                _ => Muted
            });

        if (analysis.WarningList.Any())
        {
            writer.Heading("Warnings");
            foreach (var warning in analysis.WarningList) writer.Paragraph($"• {warning}", Ink);
        }
        writer.Heading("Recommendations");
        foreach (var recommendation in analysis.RecommendationList) writer.Paragraph($"• {recommendation}", Ink);

        writer.Gap(10);
        writer.Paragraph($"Analysis date: {analysis.CreatedAt:dd MMM yyyy, HH:mm}", Muted);
        writer.Paragraph("This is an automatic check based on the file's measurable properties. Colour profile (RGB or CMYK) is not analysed. Our team confirms the final artwork with you on a proof before printing.", Muted);
        if (!string.IsNullOrWhiteSpace(businessContact)) writer.Paragraph(businessContact, Muted);

        using var output = new MemoryStream();
        document.Save(output, false);
        return output.ToArray();
    }

    private sealed class PageWriter
    {
        private readonly PdfDocument document;
        private XGraphics graphics = null!;
        private double top;
        private double contentWidth;
        private double pageHeight;

        public PageWriter(PdfDocument document)
        {
            this.document = document;
            NewPage();
        }

        private void NewPage()
        {
            graphics?.Dispose();
            var page = document.AddPage();
            page.Size = PdfSharp.PageSize.A4;
            graphics = XGraphics.FromPdfPage(page);
            contentWidth = page.Width.Point - 2 * Margin;
            pageHeight = page.Height.Point;
            top = Margin;
        }

        private void Reserve(double height)
        {
            if (top + height > pageHeight - Margin) NewPage();
        }

        public void Gap(double height) => top += height;

        public void Text(string text, double size, bool bold, XColor color)
        {
            var font = new XFont("report", size, bold ? XFontStyleEx.Bold : XFontStyleEx.Regular);
            Reserve(size * 1.4);
            graphics.DrawString(text, font, new XSolidBrush(color), Margin, top + size);
            top += size * 1.4;
        }

        public void Heading(string text)
        {
            Reserve(40);
            top += 12;
            var font = new XFont("report", 12, XFontStyleEx.Bold);
            graphics.DrawString(text, font, new XSolidBrush(Magenta), Margin, top + 12);
            top += 17;
            graphics.DrawLine(new XPen(Line, 0.75), Margin, top, Margin + contentWidth, top);
            top += 6;
        }

        public void Row(string label, string? value)
        {
            var labelFont = new XFont("report", 9.5, XFontStyleEx.Regular);
            var valueFont = new XFont("report", 9.5, XFontStyleEx.Bold);
            const double labelWidth = 170;
            var lines = Wrap(value ?? "", valueFont, contentWidth - labelWidth);
            Reserve(lines.Count * 14 + 2);
            graphics.DrawString(label, labelFont, new XSolidBrush(Muted), Margin, top + 10);
            foreach (var line in lines)
            {
                graphics.DrawString(line, valueFont, new XSolidBrush(Ink), Margin + labelWidth, top + 10);
                top += 14;
            }
            top += 1;
        }

        public void Paragraph(string text, XColor color)
        {
            var font = new XFont("report", 9.5, XFontStyleEx.Regular);
            foreach (var line in Wrap(text, font, contentWidth))
            {
                Reserve(14);
                graphics.DrawString(line, font, new XSolidBrush(color), Margin, top + 10);
                top += 14;
            }
            top += 3;
        }

        public void StatusBar(string status)
        {
            var fill = status switch
            {
                AnalysisStatuses.PrintReady => XColor.FromArgb(0x1F, 0x7A, 0x4A),
                AnalysisStatuses.NotRecommended => XColor.FromArgb(0xC8, 0x28, 0x1C),
                _ => XColor.FromArgb(0xF5, 0xB7, 0x00)
            };
            Reserve(32);
            graphics.DrawRectangle(new XSolidBrush(fill), Margin, top, contentWidth, 30);
            var font = new XFont("report", 13, XFontStyleEx.Bold);
            var textColor = status == AnalysisStatuses.NeedsAttention ? Ink : XColors.White;
            graphics.DrawString($"Status: {status}", font, new XSolidBrush(textColor), Margin + 12, top + 20);
            top += 30;
        }

        private List<string> Wrap(string text, XFont font, double width)
        {
            var lines = new List<string>();
            var current = "";
            foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var candidate = current.Length == 0 ? word : $"{current} {word}";
                if (graphics.MeasureString(candidate, font).Width <= width)
                {
                    current = candidate;
                    continue;
                }
                if (current.Length > 0) lines.Add(current);
                current = word;
                // A very long file name has no spaces to break on, so it is cut to fit.
                while (graphics.MeasureString(current, font).Width > width && current.Length > 1)
                {
                    var fit = current.Length - 1;
                    while (fit > 1 && graphics.MeasureString(current[..fit], font).Width > width) fit--;
                    lines.Add(current[..fit]);
                    current = current[fit..];
                }
            }
            if (current.Length > 0) lines.Add(current);
            return lines.Count == 0 ? [""] : lines;
        }
    }
}
