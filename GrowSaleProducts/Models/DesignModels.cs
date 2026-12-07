using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Models;

public static class DesignStatuses
{
    public const string Draft = "Draft";
    public const string Submitted = "Submitted";
    public const string UnderReview = "Under Review";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
    public static readonly string[] All = [Draft, Submitted, UnderReview, Approved, Rejected];
}

public static class DesignUnits
{
    public const string Millimetres = "mm";
    public const string Centimetres = "cm";
    public const string Inches = "in";
    public static readonly string[] All = [Millimetres, Centimetres, Inches];

    public static double ToInches(double value, string unit) => unit switch
    {
        Millimetres => value / 25.4,
        Centimetres => value / 2.54,
        _ => value
    };

    public static string Label(string unit) => unit == Inches ? "inches" : unit;
}

// The look of the product mockup a category previews on. The artwork lives in wwwroot/images/mockups.
public static class MockupTypes
{
    public const string Flat = "flat";
    public static readonly string[] All = ["tshirt", "card", "invitation", "banner", "poster", "mug", "gift", "box", "sticker", Flat];
}

public class DesignCategory
{
    public int Id { get; set; }
    [Required, StringLength(80)] public string Name { get; set; } = "";
    [Required, StringLength(100)] public string Slug { get; set; } = "";
    [StringLength(300)] public string? Description { get; set; }
    [StringLength(40), Display(Name = "Icon")] public string Icon { get; set; } = "bi-palette";
    [Display(Name = "Display order")] public int DisplayOrder { get; set; }
    [Display(Name = "Active")] public bool IsActive { get; set; } = true;
    [Required, StringLength(20), Display(Name = "Product mockup")] public string MockupType { get; set; } = MockupTypes.Flat;
    // Which PrintChecker profile judges designs in this category (see appsettings.json).
    [Required, StringLength(40), Display(Name = "Print profile")] public string PrintProfileKey { get; set; } = "digital";
    [Display(Name = "Has a back side")] public bool HasBackSide { get; set; }
    [Display(Name = "Printing category")] public int? ServiceCategoryId { get; set; }
    public ServiceCategory? ServiceCategory { get; set; }
    public List<DesignTemplate> Templates { get; set; } = new();
}

public class DesignTemplate
{
    public int Id { get; set; }
    [Required, StringLength(120)] public string Name { get; set; } = "";
    [StringLength(500)] public string? Description { get; set; }
    [Display(Name = "Design category")] public int DesignCategoryId { get; set; }
    public DesignCategory? Category { get; set; }
    [Display(Name = "Printing service")] public int? ServiceItemId { get; set; }
    public ServiceItem? ServiceItem { get; set; }
    [StringLength(300)] public string? PreviewImagePath { get; set; }
    public string? DesignJson { get; set; }
    [Precision(10, 2), Range(1, 20000), Display(Name = "Width")] public decimal CanvasWidth { get; set; } = 90;
    [Precision(10, 2), Range(1, 20000), Display(Name = "Height")] public decimal CanvasHeight { get; set; } = 54;
    [Required, StringLength(5)] public string Unit { get; set; } = DesignUnits.Millimetres;
    [StringLength(300), Display(Name = "Customization options")] public string? CustomizationOptions { get; set; } = "Text, Images, Colours";
    [Display(Name = "Active")] public bool IsActive { get; set; } = true;
    // How many saved designs started from this template; drives the Popular list.
    public int UseCount { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

public class CustomerDesign
{
    public int Id { get; set; }
    [Required] public string CustomerUserId { get; set; } = "";
    public IdentityUser? Customer { get; set; }
    public int? TemplateId { get; set; }
    public DesignTemplate? Template { get; set; }
    [Required, StringLength(120)] public string DesignName { get; set; } = "";
    public int? CategoryId { get; set; }
    public DesignCategory? Category { get; set; }
    [StringLength(120)] public string? ProductType { get; set; }
    [Precision(10, 2)] public decimal CanvasWidth { get; set; }
    [Precision(10, 2)] public decimal CanvasHeight { get; set; }
    [StringLength(5)] public string Unit { get; set; } = DesignUnits.Millimetres;
    [StringLength(12)] public string Orientation { get; set; } = "Landscape";
    public string? DesignJson { get; set; }
    // GUID file names inside the private uploads folder, reached only through an access check.
    [StringLength(100)] public string? PreviewImagePath { get; set; }
    [StringLength(100)] public string? BackPreviewImagePath { get; set; }
    [StringLength(100)] public string? PrintFilePath { get; set; }
    [StringLength(100)] public string? BackPrintFilePath { get; set; }
    public string Status { get; set; } = DesignStatuses.Draft;
    [StringLength(500)] public string? ReviewNote { get; set; }
    // A revision is a new draft copied from a design that can no longer be edited.
    public int? ParentDesignId { get; set; }
    public CustomerDesign? ParentDesign { get; set; }
    public int Revision { get; set; } = 1;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    [NotMapped] public bool IsEditable => Status == DesignStatuses.Draft;
}

public class DesignAsset
{
    public int Id { get; set; }
    [Required] public string CustomerUserId { get; set; } = "";
    public IdentityUser? Customer { get; set; }
    [Required, StringLength(100)] public string FileName { get; set; } = "";
    [StringLength(255)] public string OriginalName { get; set; } = "";
    [StringLength(60)] public string ContentType { get; set; } = "";
    public long FileSize { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

public static class AnalysisStatuses
{
    public const string PrintReady = "Print Ready";
    public const string NeedsAttention = "Needs Attention";
    public const string NotRecommended = "Not Recommended";

    public static string BadgeClass(string? status) => status switch
    {
        PrintReady => "bg-success",
        NeedsAttention => "bg-warning text-dark",
        NotRecommended => "bg-danger",
        _ => "bg-secondary"
    };
}

public class DesignAnalysis
{
    public int Id { get; set; }
    [Required] public string OwnerUserId { get; set; } = "";
    public IdentityUser? Owner { get; set; }
    public int? CustomerDesignId { get; set; }
    public CustomerDesign? CustomerDesign { get; set; }
    public int? EnquiryId { get; set; }
    public Enquiry? Enquiry { get; set; }

    [StringLength(255)] public string OriginalFileName { get; set; } = "";
    [StringLength(100)] public string StoredFileName { get; set; } = "";
    [StringLength(10)] public string FileFormat { get; set; } = "";
    public long FileSize { get; set; }
    public int? ImageWidth { get; set; }
    public int? ImageHeight { get; set; }
    public int? PageCount { get; set; }

    // What the customer told us about the job.
    public int? ServiceCategoryId { get; set; }
    public ServiceCategory? ServiceCategory { get; set; }
    public int? ServiceItemId { get; set; }
    public ServiceItem? ServiceItem { get; set; }
    [StringLength(40)] public string PrintProfileKey { get; set; } = "";
    [StringLength(100)] public string PrintTypeName { get; set; } = "";
    [Precision(10, 2)] public decimal PrintWidth { get; set; }
    [Precision(10, 2)] public decimal PrintHeight { get; set; }
    [StringLength(5)] public string Unit { get; set; } = DesignUnits.Millimetres;
    [StringLength(100)] public string? Material { get; set; }
    public int? Quantity { get; set; }

    // What the analysis found. Null means the check does not apply, for example blur on a vector PDF.
    public double? EffectiveDpi { get; set; }
    public int RecommendedDpi { get; set; }
    public int MinimumDpi { get; set; }
    public double? AspectRatio { get; set; }
    public double? RequiredAspectRatio { get; set; }
    public double? AspectDifferencePercent { get; set; }
    public double? SharpnessScore { get; set; }
    public bool? HasTransparency { get; set; }
    [StringLength(20)] public string AnalysisStatus { get; set; } = AnalysisStatuses.NeedsAttention;
    public string ChecksJson { get; set; } = "[]";
    public string? Warnings { get; set; }
    public string? Recommendations { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    [NotMapped] public IEnumerable<string> WarningList => (Warnings ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
    [NotMapped] public IEnumerable<string> RecommendationList => (Recommendations ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
}

// Form models keep model binding away from fields a user must not set.
public class DesignCheckForm
{
    [Display(Name = "Printing category")] public int? ServiceCategoryId { get; set; }
    [Display(Name = "Product or service")] public int? ServiceItemId { get; set; }
    [Required(ErrorMessage = "Choose a printing type."), StringLength(40), Display(Name = "Printing type")] public string PrintProfileKey { get; set; } = "";
    [Range(0.1, 20000, ErrorMessage = "Enter the final printed width."), Display(Name = "Final printing width")] public decimal? PrintWidth { get; set; }
    [Range(0.1, 20000, ErrorMessage = "Enter the final printed height."), Display(Name = "Final printing height")] public decimal? PrintHeight { get; set; }
    [Required, StringLength(5), Display(Name = "Measurement unit")] public string Unit { get; set; } = DesignUnits.Millimetres;
    [StringLength(100), Display(Name = "Intended printing material")] public string? Material { get; set; }
    [Range(1, 1000000, ErrorMessage = "Enter a quantity of at least 1."), Display(Name = "Printing quantity")] public int? Quantity { get; set; }
}

public class NewDesignForm
{
    [Required(ErrorMessage = "Give your design a name."), StringLength(120), Display(Name = "Design name")] public string DesignName { get; set; } = "My design";
    [Required(ErrorMessage = "Choose a printing category."), Display(Name = "Printing category")] public int? CategoryId { get; set; }
    [Required(ErrorMessage = "Choose or type a product type."), StringLength(120), Display(Name = "Product type")] public string ProductType { get; set; } = "";
    [Range(1, 20000, ErrorMessage = "Enter the canvas width."), Display(Name = "Canvas width")] public decimal? CanvasWidth { get; set; }
    [Range(1, 20000, ErrorMessage = "Enter the canvas height."), Display(Name = "Canvas height")] public decimal? CanvasHeight { get; set; }
    [Required, StringLength(5), Display(Name = "Measurement unit")] public string Unit { get; set; } = DesignUnits.Millimetres;
    [Required, StringLength(12)] public string Orientation { get; set; } = "Landscape";
}

// Everything the browser editor needs. Shared by the customer editor and the admin template editor.
public class DesignEditorModel
{
    public string Mode { get; set; } = "customer";
    public int DesignId { get; set; }
    public int? TemplateId { get; set; }
    public string DesignName { get; set; } = "";
    public string? DesignJson { get; set; }
    public decimal Width { get; set; }
    public decimal Height { get; set; }
    public string Unit { get; set; } = DesignUnits.Millimetres;
    public bool HasBack { get; set; }
    public string Mockup { get; set; } = MockupTypes.Flat;
    public string? CategoryName { get; set; }
    public string? ProfileName { get; set; }
    public string SaveUrl { get; set; } = "";
    public string UploadUrl { get; set; } = "";
    public string? AssetsUrl { get; set; }
    public string? PrintFilesUrl { get; set; }
    public string BackUrl { get; set; } = "";
}

public record CanvasPreset(string Mockup, string Name, decimal Width, decimal Height, string Unit);

// Common sizes offered on the Build Your Own page. Customers can always type their own.
public static class CanvasPresets
{
    public static readonly CanvasPreset[] All =
    [
        new("card", "Business card", 90, 54, DesignUnits.Millimetres),
        new("invitation", "Invitation A5", 148, 210, DesignUnits.Millimetres),
        new("invitation", "Invitation square", 150, 150, DesignUnits.Millimetres),
        new("poster", "Poster A3", 297, 420, DesignUnits.Millimetres),
        new("poster", "Poster A2", 420, 594, DesignUnits.Millimetres),
        new("poster", "Poster 18 × 24 in", 18, 24, DesignUnits.Inches),
        new("banner", "Flex banner 3 × 6 ft", 72, 36, DesignUnits.Inches),
        new("banner", "Flex banner 4 × 8 ft", 96, 48, DesignUnits.Inches),
        new("tshirt", "T-shirt front print", 30, 40, DesignUnits.Centimetres),
        new("mug", "Mug wrap", 200, 85, DesignUnits.Millimetres),
        new("gift", "Tote bag print", 25, 30, DesignUnits.Centimetres),
        new("box", "Packaging panel", 200, 150, DesignUnits.Millimetres),
        new("sticker", "Round sticker 50 mm", 50, 50, DesignUnits.Millimetres),
        new("sticker", "Product label", 100, 60, DesignUnits.Millimetres),
        new("flat", "A4 page", 210, 297, DesignUnits.Millimetres)
    ];
}
