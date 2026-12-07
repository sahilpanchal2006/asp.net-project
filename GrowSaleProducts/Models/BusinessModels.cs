using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace GrowSaleProducts.Models;

public class ServiceCategory
{
    public int Id { get; set; }
    [Required, StringLength(80)] public string Name { get; set; } = "";
    [Required, StringLength(100)] public string Slug { get; set; } = "";
    public string? Description { get; set; }
    public List<ServiceItem> Services { get; set; } = new();
}

public class ServiceItem
{
    public int Id { get; set; }
    [Required, StringLength(100)] public string Title { get; set; } = "";
    [Required, StringLength(120)] public string Slug { get; set; } = "";
    public int CategoryId { get; set; }
    public ServiceCategory? Category { get; set; }
    [Required, StringLength(250)] public string ShortDescription { get; set; } = "";
    public string? FullDescription { get; set; }
    public string? ImagePath { get; set; }
    public bool IsFeatured { get; set; }
    public string PricingType { get; set; } = "Request for Price";
}

public class PortfolioWork
{
    public int Id { get; set; }
    [Required, StringLength(120)] public string ProjectTitle { get; set; } = "";
    public int ServiceItemId { get; set; }
    public ServiceItem? ServiceItem { get; set; }
    public string? ClientIndustry { get; set; }
    public string? MaterialType { get; set; }
    public string? ImagePath { get; set; }
    public DateTime? CompletionDate { get; set; }
}

public class Enquiry
{
    public int Id { get; set; }
    [Required(ErrorMessage = "Please enter your name."), StringLength(100), Display(Name = "Your name")] public string ClientName { get; set; } = "";
    [StringLength(150), Display(Name = "Company name")] public string? CompanyName { get; set; }
    [Required(ErrorMessage = "Please enter your phone number."), Phone(ErrorMessage = "Please enter a valid phone number.")] public string Phone { get; set; } = "";
    [EmailAddress(ErrorMessage = "Please enter a valid email address.")] public string? Email { get; set; }
    public int? ServiceItemId { get; set; }
    public ServiceItem? ServiceItem { get; set; }
    [Range(1, 1000000, ErrorMessage = "Enter a quantity of at least 1.")] public int? Quantity { get; set; }
    public string? MaterialType { get; set; }
    [StringLength(1500)] public string? Message { get; set; }
    public string? DesignFilePath { get; set; }
    [NotMapped, Display(Name = "Reference image or design")]
    public IFormFile? ReferenceFile { get; set; }
    public string Status { get; set; } = "New";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    // Set when a logged-in customer sends the enquiry, so it appears in their portal.
    public string? CustomerUserId { get; set; }
    public IdentityUser? Customer { get; set; }
    // The administrator responsible for following up this lead.
    public string? AssignedToUserId { get; set; }
    public IdentityUser? AssignedTo { get; set; }

    // Printing priority chosen by the customer.
    [StringLength(20), Display(Name = "Printing priority")] public string PriorityType { get; set; } = PrintPriorities.Standard;
    [DataType(DataType.Date), Display(Name = "Required completion date")] public DateTime? RequestedCompletionDate { get; set; }
    [DataType(DataType.Date), Display(Name = "Preferred pickup date")] public DateTime? PreferredPickupDate { get; set; }
    [Range(1, 1000000, ErrorMessage = "Enter a quantity of at least 1."), Display(Name = "Required quantity")] public int? RequiredQuantity { get; set; }
    [StringLength(500), Display(Name = "Reason for urgent request")] public string? UrgentReason { get; set; }
    [StringLength(1000), Display(Name = "Additional instructions")] public string? UrgentInstructions { get; set; }

    // The admin's decision. BindNever keeps every posted form away from these fields.
    [BindNever, StringLength(30)] public string ExpressApprovalStatus { get; set; } = ExpressApprovalStatuses.NotRequired;
    [BindNever] public DateTime? ConfirmedCompletionDate { get; set; }
    [BindNever] public DateTime? SuggestedCompletionDate { get; set; }
    [BindNever, StringLength(500)] public string? ExpressRejectionReason { get; set; }
    [BindNever, StringLength(1000)] public string? ExpressAdminNotes { get; set; }
    [BindNever, StringLength(256)] public string? ExpressDecidedBy { get; set; }
    [BindNever] public DateTime? ExpressDecidedAt { get; set; }

    // The Design Studio design this enquiry asks us to print.
    [BindNever] public int? CustomerDesignId { get; set; }
    public CustomerDesign? CustomerDesign { get; set; }
}

public class Testimonial
{
    public int Id { get; set; }
    [Required] public string CustomerName { get; set; } = "";
    public string? Company { get; set; }
    [Required, StringLength(500)] public string Message { get; set; } = "";
    [Range(1, 5)] public int Rating { get; set; } = 5;
    public bool IsApproved { get; set; }
    // Set when a customer reviews a delivered order, which makes the review verified.
    public int? OrderId { get; set; }
    public Order? Order { get; set; }
}

public class Faq
{
    public int Id { get; set; }
    [Required] public string Question { get; set; } = "";
    [Required] public string Answer { get; set; } = "";
    public int DisplayOrder { get; set; }
}
