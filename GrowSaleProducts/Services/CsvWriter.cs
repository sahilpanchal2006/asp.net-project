using System.Text;

namespace GrowSaleProducts.Services;

public static class CsvWriter
{
    public static byte[] Build(IEnumerable<string> headers, IEnumerable<IEnumerable<object?>> rows)
    {
        var csv = new StringBuilder();
        csv.AppendLine(string.Join(",", headers.Select(Escape)));
        foreach (var row in rows)
            csv.AppendLine(string.Join(",", row.Select(Escape)));
        // The byte order mark tells Excel the file is UTF-8, so the rupee sign and names display correctly.
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv.ToString())];
    }

    private static string Escape(object? value)
    {
        var text = value switch
        {
            null => "",
            DateTime date => date.ToString("yyyy-MM-dd"),
            _ => value.ToString() ?? ""
        };
        // Enquiry text comes from the public. A leading = + - or @ would run as a formula in Excel.
        if (value is string && text.Length > 0 && "=+-@".Contains(text[0])) text = "'" + text;
        return $"\"{text.Replace("\"", "\"\"")}\"";
    }
}
