namespace GrowSaleProducts.Services;

// Bound from the PrintChecker section of appsettings.json, so the print rules
// can be changed for each kind of job without touching the code.
public class PrintCheckerOptions
{
    public int MaxUploadMb { get; set; } = 25;
    public long MaxImagePixels { get; set; } = 120_000_000;
    public int MinimumLongSidePixels { get; set; } = 500;
    public double AspectWarningPercent { get; set; } = 2;
    public double AspectFailPercent { get; set; } = 15;
    public double BlurFailScore { get; set; } = 25;
    public double BlurWarningScore { get; set; } = 80;
    public double FlatContrast { get; set; } = 6;
    public double EdgeContentShare { get; set; } = 0.02;
    public List<PrintProfile> Profiles { get; set; } = [];

    public PrintProfile? Find(string? key) => Profiles.FirstOrDefault(x => x.Key == key);
}

public class PrintProfile
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public int RecommendedDpi { get; set; } = 300;
    public int MinimumDpi { get; set; } = 150;
    public double BleedMm { get; set; }
    public double SafeMarginMm { get; set; } = 3;
    // A logo with see-through areas matters on some jobs and not on others.
    public bool TransparencyMatters { get; set; } = true;
    public List<string> PreferredFormats { get; set; } = [];
    public List<string> DiscouragedFormats { get; set; } = [];
    public string? FormatAdvice { get; set; }
    // Service category names that normally use this profile, used only to preselect the list.
    public List<string> ServiceCategories { get; set; } = [];
}

public static class CheckStatuses
{
    public const string Pass = "Pass";
    public const string Warn = "Warn";
    public const string Fail = "Fail";
    public const string Info = "Info";
}

public class AnalysisCheck
{
    public string Group { get; set; } = "";
    public string Name { get; set; } = "";
    public string Status { get; set; } = CheckStatuses.Info;
    public string Message { get; set; } = "";
    public string? Recommendation { get; set; }
}
