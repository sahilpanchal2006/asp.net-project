using System.Text.Json;
using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using Microsoft.Extensions.Options;

namespace GrowSaleProducts.Services;

// Runs a check and saves what it found, for both uploaded files and Design Studio designs.
public class DesignAnalysisService(ApplicationDbContext db, PrintDesignAnalyzer analyzer, DesignFileStore files, IOptions<PrintCheckerOptions> options)
{
    private readonly PrintCheckerOptions settings = options.Value;

    public record Job(string OwnerUserId, string OriginalFileName, string Format, long FileSize, string StoredFileName, PrintProfile Profile,
        decimal Width, decimal Height, string Unit, int? ServiceCategoryId, int? ServiceItemId, string? Material, int? Quantity, int? CustomerDesignId, PrintDesignAnalyzer.DesignImageFinding? EditorImages);

    public async Task<(DesignAnalysis? Analysis, string? Error)> RunAsync(Job job)
    {
        var path = files.PathOf(DesignFileStore.Analyses, job.StoredFileName);
        if (path is null) return (null, "The uploaded file could not be found. Please try again.");

        var widthInches = DesignUnits.ToInches((double)job.Width, job.Unit);
        var heightInches = DesignUnits.ToInches((double)job.Height, job.Unit);
        var result = analyzer.Analyze(path, job.Format, job.Profile, widthInches, heightInches, job.EditorImages);
        if (result.FatalError is not null)
        {
            files.Delete(DesignFileStore.Analyses, job.StoredFileName);
            return (null, result.FatalError);
        }

        var warnings = result.Checks.Where(x => x.Status is CheckStatuses.Warn or CheckStatuses.Fail).Select(x => x.Message);
        var recommendations = result.Checks.Where(x => !string.IsNullOrEmpty(x.Recommendation)).Select(x => x.Recommendation!).Distinct().ToList();
        var status = PrintDesignAnalyzer.Overall(result.Checks);
        if (recommendations.Count == 0)
            recommendations.Add("Your design looks ready. Our team will still check it with you before printing.");

        var analysis = new DesignAnalysis
        {
            OwnerUserId = job.OwnerUserId,
            CustomerDesignId = job.CustomerDesignId,
            OriginalFileName = Path.GetFileName(job.OriginalFileName),
            StoredFileName = job.StoredFileName,
            FileFormat = job.Format,
            FileSize = job.FileSize,
            ImageWidth = result.Width,
            ImageHeight = result.Height,
            PageCount = result.PageCount,
            ServiceCategoryId = job.ServiceCategoryId,
            ServiceItemId = job.ServiceItemId,
            PrintProfileKey = job.Profile.Key,
            PrintTypeName = job.Profile.Name,
            PrintWidth = job.Width,
            PrintHeight = job.Height,
            Unit = job.Unit,
            Material = job.Material,
            Quantity = job.Quantity,
            EffectiveDpi = result.EffectiveDpi,
            RecommendedDpi = job.Profile.RecommendedDpi,
            MinimumDpi = job.Profile.MinimumDpi,
            AspectRatio = result.AspectRatio,
            RequiredAspectRatio = result.RequiredAspectRatio,
            AspectDifferencePercent = result.AspectDifferencePercent,
            SharpnessScore = result.SharpnessScore,
            HasTransparency = result.HasTransparency,
            AnalysisStatus = status,
            ChecksJson = JsonSerializer.Serialize(result.Checks),
            Warnings = string.Join('\n', warnings),
            Recommendations = string.Join('\n', recommendations)
        };
        db.DesignAnalyses.Add(analysis);
        await db.SaveChangesAsync();
        return (analysis, null);
    }

    public static List<AnalysisCheck> ChecksOf(DesignAnalysis analysis)
    {
        try
        {
            return JsonSerializer.Deserialize<List<AnalysisCheck>>(analysis.ChecksJson) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public PrintProfile DefaultProfile() => settings.Profiles.First();
}
