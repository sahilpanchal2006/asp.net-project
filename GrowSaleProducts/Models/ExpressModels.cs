using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Models;

// The speeds a customer can ask for on an enquiry and that a quotation is priced at.
public static class PrintPriorities
{
    public const string Standard = "Standard";
    public const string Express = "Express";
    public const string SuperExpress = "Super Express";
    public static readonly string[] All = [Standard, Express, SuperExpress];
    public static readonly string[] Urgent = [Express, SuperExpress];

    public static bool IsUrgent(string? priority) => priority is Express or SuperExpress;
}

// The labels production works from. Stored in Order.Priority.
public static class OrderPriorities
{
    public const string Normal = "Normal";
    public const string Express = "Express";
    public const string SuperExpress = "Super Express";
    public static readonly string[] All = [Normal, Express, SuperExpress];

    public static string FromPrintPriority(string? priority) => priority switch
    {
        PrintPriorities.Express => Express,
        PrintPriorities.SuperExpress => SuperExpress,
        _ => Normal
    };

    public static string BadgeClass(string? priority) => priority switch
    {
        SuperExpress => "priority-super",
        Express => "priority-express",
        _ => "priority-normal"
    };

    public static string Label(string? priority) => (priority ?? Normal).ToUpperInvariant();
}

public static class ExpressApprovalStatuses
{
    public const string NotRequired = "Not Required";
    public const string Pending = "Pending";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
    public const string AlternativeSuggested = "Alternative Suggested";
    public const string ConvertedToStandard = "Converted to Standard";

    public static string BadgeClass(string? status) => status switch
    {
        Pending => "bg-warning text-dark",
        AlternativeSuggested => "bg-info text-dark",
        Approved => "bg-success",
        Rejected => "bg-danger",
        _ => "bg-secondary"
    };
}

// One row for each urgent tier. Everything a customer is charged or promised comes from here.
public class ExpressPrintingSetting
{
    public int Id { get; set; }
    [Required, StringLength(20)] public string PriorityType { get; set; } = PrintPriorities.Express;
    [Display(Name = "Offer this option")] public bool IsEnabled { get; set; } = true;
    [Precision(5, 2), Range(0, 100), Display(Name = "Additional charge (%)")] public decimal ChargePercent { get; set; }
    [Precision(12, 2), Range(0, 100000000), Display(Name = "Minimum order amount (₹)")] public decimal MinimumOrderAmount { get; set; }
    [Range(0, 365), Display(Name = "Estimated processing days")] public int EstimatedProcessingDays { get; set; }
    [Range(0, 365), Display(Name = "Earliest date, in days from today")] public int MinimumLeadDays { get; set; }
    [Range(0, 10000), Display(Name = "Maximum open jobs (0 = no limit)")] public int MaxActiveOrders { get; set; }
    [Display(Name = "Allow Sunday completion")] public bool AllowSundayCompletion { get; set; }
    [StringLength(300), Display(Name = "Description shown to customers")] public string? Description { get; set; }
}

// What the admin decides about an urgent request. Bound separately so the customer form cannot set it.
public class ExpressDecisionForm
{
    public string Decision { get; set; } = "";
    public DateTime? ConfirmedCompletionDate { get; set; }
    public DateTime? SuggestedCompletionDate { get; set; }
    [StringLength(500)] public string? RejectionReason { get; set; }
    [StringLength(1000)] public string? InternalNotes { get; set; }
}
