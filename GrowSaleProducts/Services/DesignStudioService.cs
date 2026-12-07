using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace GrowSaleProducts.Services;

// What Design Studio pages share: who may see a design, how a saved file is checked, and revisions.
public partial class DesignStudioService(ApplicationDbContext db, DesignFileStore files)
{
    public const int MaxDesignJsonLength = 2 * 1024 * 1024;
    public const long MaxAssetBytes = 10 * 1024 * 1024;
    public const long MaxPreviewBytes = 8 * 1024 * 1024;
    public const long MaxPrintBytes = 40 * 1024 * 1024;
    private const double LogicalLongSide = 1200;

    // Image sources must be files on this site. This stops a saved design from loading an outside
    // address (and leaking who opened it), or embedding data the upload checks never saw.
    [GeneratedRegex(@"^/(DesignStudio/Asset/\d+|uploads/templates/[a-zA-Z0-9_-]+\.(png|jpe?g|webp)|images/[a-zA-Z0-9_/-]+\.(png|jpe?g|webp|svg))$")]
    private static partial Regex AllowedImageSource();

    public static double LogicalPerInch(double widthInches, double heightInches) => LogicalLongSide / Math.Max(widthInches, heightInches);

    public static string? ValidateDesignJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return "The design is empty.";
        if (json.Length > MaxDesignJsonLength) return "This design is too large to save. Please remove some elements.";
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return "The design could not be read.";
            return HasDisallowedSource(document.RootElement) ? "This design uses an image that was not uploaded here. Please upload it again." : null;
        }
        catch (JsonException)
        {
            return "The design could not be read.";
        }
    }

    private static bool HasDisallowedSource(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Array:
                return element.EnumerateArray().Any(HasDisallowedSource);
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    if (property.NameEquals("src") && property.Value.ValueKind == JsonValueKind.String && !AllowedImageSource().IsMatch(property.Value.GetString()!))
                        return true;
                    if (HasDisallowedSource(property.Value)) return true;
                }
                return false;
            default:
                return false;
        }
    }

    // A customer sees their own designs, the admin sees all, and staff see those on a job assigned to them.
    public async Task<bool> CanViewAsync(ClaimsPrincipal user, CustomerDesign design)
    {
        if (user.IsInRole(AppRoles.Admin) || design.CustomerUserId == user.UserId()) return true;
        var userId = user.UserId();
        return user.IsDesignAndProduction() && await AssignedOrdersFor(design.Id).AnyAsync(order =>
            order.DesignerId == userId || order.ProductionStaffId == userId || (order.DesignerId == null && order.ProductionStaffId == null));
    }

    public async Task<bool> CanViewAsync(ClaimsPrincipal user, DesignAnalysis analysis)
    {
        if (user.IsInRole(AppRoles.Admin) || analysis.OwnerUserId == user.UserId()) return true;
        if (!user.IsDesignAndProduction()) return false;
        var userId = user.UserId();
        if (analysis.EnquiryId is { } enquiryId && await db.Orders.AnyAsync(x => x.Quotation!.EnquiryId == enquiryId && (x.DesignerId == userId || x.ProductionStaffId == userId || (x.DesignerId == null && x.ProductionStaffId == null)))) return true;
        return analysis.CustomerDesignId is { } designId && await AssignedOrdersFor(designId).AnyAsync(x => x.DesignerId == userId || x.ProductionStaffId == userId || (x.DesignerId == null && x.ProductionStaffId == null));
    }

    private IQueryable<Order> AssignedOrdersFor(int designId) => db.Orders.Where(x => x.Quotation!.Enquiry!.CustomerDesignId == designId);

    // Decodes the image, so a file that merely starts with the right bytes is refused.
    public static (int Width, int Height)? ReadImageSize(string path)
    {
        using var codec = SKCodec.Create(path);
        return codec is null ? null : (codec.Info.Width, codec.Info.Height);
    }

    public async Task<(string? FileName, string? Error)> SaveRenderedImageAsync(IFormFile? file, string folder, long maxBytes)
    {
        var (format, error) = await UploadInspector.InspectAsync(file, [UploadInspector.Png], maxBytes);
        if (format is null) return (null, error);
        var fileName = await files.SaveAsync(folder, file!, ".png");
        if (ReadImageSize(files.PathOf(folder, fileName)!) is null)
        {
            files.Delete(folder, fileName);
            return (null, "The image could not be read.");
        }
        return (fileName, null);
    }

    public async Task<CustomerDesign> CopyAsync(CustomerDesign source, string name, bool asRevision)
    {
        var copy = new CustomerDesign
        {
            CustomerUserId = source.CustomerUserId,
            TemplateId = source.TemplateId,
            DesignName = name,
            CategoryId = source.CategoryId,
            ProductType = source.ProductType,
            CanvasWidth = source.CanvasWidth,
            CanvasHeight = source.CanvasHeight,
            Unit = source.Unit,
            Orientation = source.Orientation,
            DesignJson = source.DesignJson,
            PreviewImagePath = await files.CopyAsync(DesignFileStore.Previews, source.PreviewImagePath, DesignFileStore.Previews),
            BackPreviewImagePath = await files.CopyAsync(DesignFileStore.Previews, source.BackPreviewImagePath, DesignFileStore.Previews),
            ParentDesignId = asRevision ? source.Id : null,
            Revision = asRevision ? source.Revision + 1 : 1
        };
        db.CustomerDesigns.Add(copy);
        await db.SaveChangesAsync();
        return copy;
    }

    // Removes a design's files, and any uploaded image no other design of this customer uses.
    public async Task DeleteDesignFilesAsync(CustomerDesign design)
    {
        files.Delete(DesignFileStore.Previews, design.PreviewImagePath);
        files.Delete(DesignFileStore.Previews, design.BackPreviewImagePath);
        files.Delete(DesignFileStore.PrintFiles, design.PrintFilePath);
        files.Delete(DesignFileStore.PrintFiles, design.BackPrintFilePath);

        var usedHere = AssetIdsIn(design.DesignJson);
        if (usedHere.Count == 0) return;
        var otherJson = await db.CustomerDesigns.Where(x => x.CustomerUserId == design.CustomerUserId && x.Id != design.Id).Select(x => x.DesignJson).ToListAsync();
        var usedElsewhere = otherJson.SelectMany(AssetIdsIn).ToHashSet();
        var orphans = await db.DesignAssets.Where(x => x.CustomerUserId == design.CustomerUserId && usedHere.Contains(x.Id)).ToListAsync();
        foreach (var asset in orphans.Where(x => !usedElsewhere.Contains(x.Id)))
        {
            files.Delete(DesignFileStore.Assets, asset.FileName);
            db.DesignAssets.Remove(asset);
        }
        await db.SaveChangesAsync();
    }

    [GeneratedRegex(@"/DesignStudio/Asset/(\d+)")]
    private static partial Regex AssetReference();

    private static HashSet<int> AssetIdsIn(string? json) =>
        string.IsNullOrEmpty(json) ? [] : AssetReference().Matches(json).Select(x => int.Parse(x.Groups[1].Value)).ToHashSet();
}
