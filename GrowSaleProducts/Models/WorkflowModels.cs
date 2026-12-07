using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Models;

// Extra details for a login. Identity's own user table is left untouched,
// so the existing admin accounts keep working without any data conversion.
public class UserProfile
{
    public int Id { get; set; }
    [Required] public string UserId { get; set; } = "";
    public IdentityUser? User { get; set; }
    [Required, StringLength(100), Display(Name = "Full name")] public string FullName { get; set; } = "";
    [Phone, StringLength(20)] public string? Phone { get; set; }
    [StringLength(150), Display(Name = "Company name")] public string? CompanyName { get; set; }
    [StringLength(300)] public string? Address { get; set; }
    [StringLength(15), Display(Name = "GST number")] public string? GstNumber { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

// An enquiry's status follows what really happened to its quotations and order, so it cannot
// disagree with them or be moved back by hand. Only Contacted and Closed are set directly.
public static class EnquiryStatuses
{
    public const string New = "New";
    public const string Contacted = "Contacted";
    public const string Quoted = "Quoted";
    public const string Accepted = "Accepted";
    public const string Rejected = "Rejected";
    public const string InOrder = "In Order";
    public const string Completed = "Completed";
    public const string Closed = "Closed";

    // The ones waiting on the business rather than on the customer.
    public static readonly string[] NeedAction = [New, Contacted, Accepted, Rejected];

    public static readonly string[] Steps = ["Received", "Quotation", "Accepted", "In progress", "Completed"];

    public static int StepIndex(string status) => status switch
    {
        New or Contacted => 0,
        Quoted or Rejected => 1,
        Accepted => 2,
        InOrder => 3,
        Completed => 4,
        _ => -1
    };

    // Quotations must be loaded with their orders.
    public static string Derive(string current, IReadOnlyCollection<Quotation> quotations)
    {
        var orders = quotations.Where(x => x.Order is not null).Select(x => x.Order!).ToList();
        if (orders.Any(x => x.Stage == OrderStages.Delivered)) return Completed;
        if (orders.Any(x => x.Stage != OrderStages.Cancelled)) return InOrder;
        if (orders.Count > 0) return Closed;
        if (current == Closed) return Closed;
        if (quotations.Any(x => x.Status == QuoteStatuses.Accepted)) return Accepted;

        var latest = quotations.Where(x => x.Status != QuoteStatuses.Draft).MaxBy(x => x.Id);
        if (latest is not null) return latest.Status == QuoteStatuses.Rejected ? Rejected : Quoted;

        // Nothing has been sent, so it cannot be further along than having been contacted.
        return current == New ? New : Contacted;
    }

    public static bool CanClose(string status) => status is New or Contacted or Rejected;

    public static string AdminNextStep(string status) => status switch
    {
        New or Contacted => "Create a quotation",
        Quoted => "Waiting for the customer's answer",
        Accepted => "Convert to order",
        Rejected => "Send a revised quotation or close it",
        InOrder => "Follow the order",
        Completed => "Nothing more to do",
        Closed => "Closed",
        _ => ""
    };

    public static string CustomerLabel(string status) => status switch
    {
        New => "Request received",
        Contacted => "Preparing your quote",
        Quoted => "Quote ready for you",
        Accepted => "Quote accepted",
        Rejected => "Quote rejected",
        InOrder => "Order in progress",
        Completed => "Order delivered",
        Closed => "Request closed",
        _ => status
    };

    public static string CustomerMessage(string status) => status switch
    {
        New => "We have your request and will send you a price soon.",
        Contacted => "We are working out your price and will send your quote soon.",
        Quoted => "Your quote is ready. Please open it and accept or reject it.",
        Accepted => "You accepted our quote. We are confirming your order and it will appear under My Orders soon.",
        Rejected => "You rejected this quote. We may send you a revised one.",
        InOrder => "You accepted our quote and your order is being worked on.",
        Completed => "Your order has been delivered. Thank you!",
        Closed => "This request has been closed. Please send a new request if you still need this.",
        _ => ""
    };
}

public static class QuoteStatuses
{
    public const string Draft = "Draft";
    public const string Sent = "Sent";
    public const string Accepted = "Accepted";
    public const string Rejected = "Rejected";
    public static readonly string[] All = [Draft, Sent, Accepted, Rejected];
}

public class Quotation
{
    public int Id { get; set; }
    [StringLength(40)] public string QuoteNumber { get; set; } = "";
    public int? EnquiryId { get; set; }
    public Enquiry? Enquiry { get; set; }
    // Filled only when the client has a website login; phone customers stay null.
    public string? CustomerUserId { get; set; }
    public IdentityUser? Customer { get; set; }
    [StringLength(100)] public string ClientName { get; set; } = "";
    [StringLength(150)] public string? CompanyName { get; set; }
    [StringLength(20)] public string ClientPhone { get; set; } = "";
    [StringLength(150)] public string? ClientEmail { get; set; }
    [Precision(5, 2)] public decimal GstPercent { get; set; } = 18;
    [Precision(12, 2)] public decimal DiscountAmount { get; set; }
    // The percentage is copied from the settings when the quotation is saved, so a later
    // settings change cannot alter a price that has already been sent.
    [StringLength(20)] public string PriorityType { get; set; } = PrintPriorities.Standard;
    [Precision(5, 2)] public decimal ExpressChargePercent { get; set; }
    [StringLength(1000)] public string? Notes { get; set; }
    public string Status { get; set; } = QuoteStatuses.Draft;
    public DateTime ValidUntil { get; set; } = DateTime.Today.AddDays(15);
    [StringLength(500)] public string? CustomerResponse { get; set; }
    [StringLength(256)] public string? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public List<QuotationItem> Items { get; set; } = new();
    public Order? Order { get; set; }

    // Totals are calculated, never stored, so they cannot drift from the line items.
    [NotMapped] public decimal Subtotal => Items.Sum(item => item.LineTotal);
    [NotMapped] public decimal BaseAmount => Math.Max(0, Subtotal - DiscountAmount);
    [NotMapped] public decimal ExpressCharge => Math.Round(BaseAmount * ExpressChargePercent / 100, 2);
    [NotMapped] public decimal TaxableAmount => BaseAmount + ExpressCharge;
    [NotMapped] public decimal GstAmount => Math.Round(TaxableAmount * GstPercent / 100, 2);
    [NotMapped] public decimal GrandTotal => TaxableAmount + GstAmount;
    [NotMapped] public bool IsExpired => Status == QuoteStatuses.Sent && ValidUntil.Date < DateTime.Today;
}

public class QuotationItem
{
    public int Id { get; set; }
    public int QuotationId { get; set; }
    public Quotation? Quotation { get; set; }
    public int? ServiceItemId { get; set; }
    public ServiceItem? ServiceItem { get; set; }
    [Required, StringLength(200)] public string Description { get; set; } = "";
    [Range(1, 1000000)] public int Quantity { get; set; } = 1;
    [Precision(12, 2), Range(0, 100000000)] public decimal UnitPrice { get; set; }
    [NotMapped] public decimal LineTotal => Quantity * UnitPrice;
}

public static class OrderStages
{
    public const string Confirmed = "Confirmed";
    public const string InDesign = "In Design";
    public const string ProofApproval = "Proof Approval";
    public const string AwaitingPayment = "Awaiting Payment";
    public const string InProduction = "In Production";
    public const string QualityCheck = "Quality Check";
    public const string Ready = "Ready for Pickup";
    public const string Delivered = "Delivered";
    public const string Cancelled = "Cancelled";

    // The normal path of a job, in order. Cancelled is deliberately not part of it.
    public static readonly string[] Path = [Confirmed, InDesign, ProofApproval, AwaitingPayment, InProduction, QualityCheck, Ready, Delivered];
    public static readonly string[] All = [.. Path, Cancelled];

    // Customers see six plain steps instead of the eight internal stages.
    public static readonly string[] CustomerSteps = ["Confirmed", "Design", "Payment", "Printing", "Ready", "Delivered"];

    public static int CustomerStepIndex(string stage) => stage switch
    {
        Confirmed => 0,
        InDesign or ProofApproval => 1,
        AwaitingPayment => 2,
        InProduction or QualityCheck => 3,
        Ready => 4,
        Delivered => 5,
        _ => -1
    };

    public static string CustomerLabel(string stage) => stage switch
    {
        Confirmed => "Order confirmed",
        InDesign => "Being designed",
        ProofApproval => "Needs your approval",
        AwaitingPayment => "Waiting for your payment",
        InProduction => "Being printed",
        QualityCheck => "Final checks",
        Ready => "Ready for pickup",
        Delivered => "Delivered",
        Cancelled => "Cancelled",
        _ => stage
    };

    // The one thing Design & Production need to do at each stage.
    public static string StaffNextStep(string stage) => stage switch
    {
        Confirmed => "Waiting for the admin to start this job.",
        InDesign => "Prepare the design and upload the proof.",
        ProofApproval => "Waiting for the customer to answer the proof.",
        AwaitingPayment => "Design approved. Waiting for the customer's payment, so do not print yet.",
        InProduction => "Print the job, record the materials used, then send it to Quality Check.",
        QualityCheck => "Check the printed job, then mark it ready for pickup.",
        Ready => "Your part is done. The admin hands this job to the customer.",
        Delivered => "This job has been delivered.",
        Cancelled => "This job was cancelled.",
        _ => ""
    };

    public static string CustomerMessage(string stage) => stage switch
    {
        Confirmed => "We have your order and will start on the design soon.",
        InDesign => "Our designer is working on your design. We will show it to you before printing.",
        ProofApproval => "Your design is ready. Please check it and tell us if it looks right.",
        AwaitingPayment => "Your design is approved. We will start printing as soon as your payment is received.",
        InProduction => "Your design is approved and your order is being printed.",
        QualityCheck => "Printing is done. We are checking the quality of your order.",
        Ready => "Your order is ready. Please collect it from our shop or contact us about delivery.",
        Delivered => "Your order has been delivered. Thank you!",
        Cancelled => "This order was cancelled. Please contact us if you have a question.",
        _ => ""
    };
}

public class Order
{
    public int Id { get; set; }
    [StringLength(40)] public string OrderNumber { get; set; } = "";
    public int? QuotationId { get; set; }
    public Quotation? Quotation { get; set; }
    public string? CustomerUserId { get; set; }
    public IdentityUser? Customer { get; set; }
    [StringLength(200)] public string Title { get; set; } = "";
    [StringLength(100)] public string ClientName { get; set; } = "";
    [StringLength(20)] public string ClientPhone { get; set; } = "";
    [StringLength(150)] public string? ClientEmail { get; set; }
    [Precision(12, 2)] public decimal Amount { get; set; }
    [Precision(5, 2)] public decimal GstPercent { get; set; }
    public string Stage { get; set; } = OrderStages.Confirmed;
    public string Priority { get; set; } = OrderPriorities.Normal;
    public DateTime? DueDate { get; set; }
    public DateTime? RequestedCompletionDate { get; set; }
    public DateTime? ConfirmedCompletionDate { get; set; }
    // Kept so the customer can be shown clearly that a promised date has moved.
    public DateTime? PreviousCompletionDate { get; set; }
    public DateTime? CompletionDateChangedAt { get; set; }
    // Copied from the quotation: Amount already includes it, this only explains the total.
    [Precision(12, 2)] public decimal ExpressCharge { get; set; }
    [Precision(5, 2)] public decimal ExpressChargePercent { get; set; }
    public string? DesignerId { get; set; }
    public IdentityUser? Designer { get; set; }
    public string? ProductionStaffId { get; set; }
    public IdentityUser? ProductionStaff { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public List<OrderStageHistory> History { get; set; } = new();
    public List<DesignProof> Proofs { get; set; } = new();
    public List<OrderMessage> Messages { get; set; } = new();
    public List<StockMovement> MaterialsUsed { get; set; } = new();
    public Invoice? Invoice { get; set; }

    [NotMapped] public decimal GstAmount => Math.Round(Amount * GstPercent / 100, 2);
    [NotMapped] public decimal Total => Amount + GstAmount;
    // Online payment opens once the design is approved, and stays open for any balance left.
    [NotMapped] public bool CanPayOnline => Stage is OrderStages.AwaitingPayment or OrderStages.InProduction or OrderStages.QualityCheck or OrderStages.Ready or OrderStages.Delivered;

    // Before printing, a standard job needs at least half paid and an express job the full amount.
    public decimal RequiredBeforePrinting(decimal invoiceTotal) => Priority == OrderPriorities.Normal ? Math.Ceiling(invoiceTotal * 50) / 100 : invoiceTotal;

    // Only a job waiting to print has a smaller first payment. After that, whatever is left is due.
    public decimal AmountDueNow(Invoice invoice) => Stage == OrderStages.AwaitingPayment
        ? Math.Max(0, RequiredBeforePrinting(invoice.Total) - invoice.PaidAmount)
        : Math.Max(0, invoice.Balance);
    // The date production is working towards.
    [NotMapped] public DateTime? Deadline => ConfirmedCompletionDate ?? RequestedCompletionDate ?? DueDate;
    [NotMapped] public bool IsOpen => Stage != OrderStages.Delivered && Stage != OrderStages.Cancelled;
    [NotMapped] public bool IsOverdue => IsOpen && Deadline.HasValue && Deadline.Value.Date < DateTime.Today;

    // A deadline lasts until the end of that day.
    public string TimeRemainingLabel()
    {
        if (!Deadline.HasValue) return "No deadline set";
        var remaining = Deadline.Value.Date.AddDays(1) - DateTime.Now;
        if (remaining < TimeSpan.Zero)
        {
            var late = -remaining;
            return late.TotalHours < 24 ? $"Overdue by {Math.Max(1, (int)late.TotalHours)}h" : $"Overdue by {(int)late.TotalDays}d {late.Hours}h";
        }
        return remaining.TotalHours < 24 ? $"{Math.Max(1, (int)remaining.TotalHours)}h left" : $"{(int)remaining.TotalDays}d {remaining.Hours}h left";
    }
}

public class OrderStageHistory
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order? Order { get; set; }
    public string Stage { get; set; } = "";
    [StringLength(500)] public string? Note { get; set; }
    [StringLength(256)] public string? ChangedBy { get; set; }
    public DateTime ChangedAt { get; set; } = DateTime.Now;
}

public static class ProofStatuses
{
    public const string Pending = "Pending";
    public const string Approved = "Approved";
    public const string ChangesRequested = "Changes Requested";
}

public class DesignProof
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order? Order { get; set; }
    public int Version { get; set; }
    // GUID file name inside the private uploads folder, never a public URL.
    [StringLength(100)] public string FileName { get; set; } = "";
    [StringLength(500)] public string? DesignerNote { get; set; }
    public string Status { get; set; } = ProofStatuses.Pending;
    [StringLength(1000)] public string? CustomerFeedback { get; set; }
    [StringLength(256)] public string? UploadedBy { get; set; }
    public DateTime UploadedAt { get; set; } = DateTime.Now;
    public DateTime? ReviewedAt { get; set; }
}

public class OrderMessage
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order? Order { get; set; }
    [StringLength(256)] public string SenderName { get; set; } = "";
    public bool FromStaff { get; set; }
    [Required, StringLength(1000)] public string Body { get; set; } = "";
    public DateTime SentAt { get; set; } = DateTime.Now;
}

public class Invoice
{
    public int Id { get; set; }
    [StringLength(40)] public string InvoiceNumber { get; set; } = "";
    public int OrderId { get; set; }
    public Order? Order { get; set; }
    public DateTime IssueDate { get; set; } = DateTime.Today;
    public DateTime DueDate { get; set; } = DateTime.Today.AddDays(15);
    // Copied from the order on purpose: an issued invoice must not change later.
    [Precision(12, 2)] public decimal Amount { get; set; }
    [Precision(5, 2)] public decimal GstPercent { get; set; }
    [Precision(12, 2)] public decimal GstAmount { get; set; }
    [Precision(12, 2)] public decimal Total { get; set; }
    public List<Payment> Payments { get; set; } = new();

    [NotMapped] public decimal PaidAmount => Payments.Sum(payment => payment.Amount);
    [NotMapped] public decimal Balance => Total - PaidAmount;
    [NotMapped] public string PaymentStatus => Balance <= 0 ? "Paid" : PaidAmount > 0 ? "Partly Paid" : "Unpaid";
}

public class Payment
{
    public int Id { get; set; }
    public int InvoiceId { get; set; }
    public Invoice? Invoice { get; set; }
    [Precision(12, 2), Range(0.01, 100000000)] public decimal Amount { get; set; }
    [Required, StringLength(30)] public string Method { get; set; } = "UPI";
    [StringLength(100)] public string? Reference { get; set; }
    public DateTime PaidOn { get; set; } = DateTime.Today;
    [StringLength(256)] public string? RecordedBy { get; set; }
    // Set only when the money came through Razorpay.
    public int? OnlinePaymentId { get; set; }
    public OnlinePayment? OnlinePayment { get; set; }
}

public static class OnlinePaymentStatuses
{
    public const string Created = "Created";
    public const string Paid = "Paid";
}

// One attempt to pay through Razorpay. It becomes a Payment only after Razorpay confirms the money was taken.
public class OnlinePayment
{
    public int Id { get; set; }
    public int InvoiceId { get; set; }
    public Invoice? Invoice { get; set; }
    [Required, StringLength(40)] public string GatewayOrderId { get; set; } = "";
    [StringLength(40)] public string? GatewayPaymentId { get; set; }
    [Precision(12, 2)] public decimal Amount { get; set; }
    [StringLength(20)] public string Status { get; set; } = OnlinePaymentStatuses.Created;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? PaidAt { get; set; }
}

public class Material
{
    public int Id { get; set; }
    [Required, StringLength(100)] public string Name { get; set; } = "";
    [Required, StringLength(20)] public string Unit { get; set; } = "pcs";
    [Precision(12, 2), Display(Name = "Quantity in stock"), Range(0, 100000000)] public decimal QuantityInStock { get; set; }
    [Precision(12, 2), Display(Name = "Reorder level"), Range(0, 100000000)] public decimal ReorderLevel { get; set; }
    [Precision(12, 2), Display(Name = "Cost per unit"), Range(0, 100000000)] public decimal CostPerUnit { get; set; }
    public List<StockMovement> Movements { get; set; } = new();

    [NotMapped] public bool IsLow => QuantityInStock <= ReorderLevel;
}

public class StockMovement
{
    public int Id { get; set; }
    public int MaterialId { get; set; }
    public Material? Material { get; set; }
    // Set when the material was consumed by a particular job.
    public int? OrderId { get; set; }
    public Order? Order { get; set; }
    public bool IsStockIn { get; set; }
    [Precision(12, 2)] public decimal Quantity { get; set; }
    [StringLength(200)] public string? Note { get; set; }
    [StringLength(256)] public string? RecordedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

public class Notification
{
    public int Id { get; set; }
    [Required] public string UserId { get; set; } = "";
    public IdentityUser? User { get; set; }
    [StringLength(100)] public string Title { get; set; } = "";
    [StringLength(300)] public string Message { get; set; } = "";
    [StringLength(200)] public string? Url { get; set; }
    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

public class AuditLog
{
    public int Id { get; set; }
    [StringLength(256)] public string UserName { get; set; } = "";
    [StringLength(60)] public string Action { get; set; } = "";
    [StringLength(60)] public string EntityType { get; set; } = "";
    [StringLength(40)] public string? EntityId { get; set; }
    [StringLength(500)] public string? Details { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

// Form models keep model binding away from fields a user must not set,
// such as a quotation's status or number (protection against over-posting).
public class QuotationForm
{
    public int? Id { get; set; }
    public int? EnquiryId { get; set; }
    [Display(Name = "Customer login")] public string? CustomerUserId { get; set; }
    [Required, StringLength(100), Display(Name = "Client name")] public string ClientName { get; set; } = "";
    [StringLength(150), Display(Name = "Company")] public string? CompanyName { get; set; }
    [Required, Phone, StringLength(20), Display(Name = "Phone")] public string ClientPhone { get; set; } = "";
    [EmailAddress, StringLength(150), Display(Name = "Email")] public string? ClientEmail { get; set; }
    [Range(0, 28), Display(Name = "GST %")] public decimal GstPercent { get; set; } = 18;
    [Range(0, 100000000), Display(Name = "Discount (₹)")] public decimal DiscountAmount { get; set; }
    // Only the priority is posted. Its percentage always comes from the settings on the server.
    [Display(Name = "Printing priority")] public string PriorityType { get; set; } = PrintPriorities.Standard;
    [DataType(DataType.Date), Display(Name = "Valid until")] public DateTime ValidUntil { get; set; } = DateTime.Today.AddDays(15);
    [StringLength(1000), Display(Name = "Terms and notes")] public string? Notes { get; set; }
    public List<QuotationItemForm> Items { get; set; } = new();
}

public class QuotationItemForm
{
    public int? ServiceItemId { get; set; }
    [Required(ErrorMessage = "Describe the item."), StringLength(200)] public string Description { get; set; } = "";
    [Range(1, 1000000, ErrorMessage = "Quantity must be at least 1.")] public int Quantity { get; set; } = 1;
    [Range(0, 100000000, ErrorMessage = "Enter a valid price.")] public decimal UnitPrice { get; set; }
}

public class UserForm
{
    public string? Id { get; set; }
    [Required, StringLength(100), Display(Name = "Full name")] public string FullName { get; set; } = "";
    [Required, EmailAddress, StringLength(256)] public string Email { get; set; } = "";
    [Phone, StringLength(20)] public string? Phone { get; set; }
    [Required] public string Role { get; set; } = AppRoles.DesignAndProduction;
    [DataType(DataType.Password), StringLength(100, MinimumLength = 8), Display(Name = "Password")] public string? Password { get; set; }
}

public class ProfileForm
{
    [Required, StringLength(100), Display(Name = "Full name")] public string FullName { get; set; } = "";
    [Phone, StringLength(20)] public string? Phone { get; set; }
    [StringLength(150), Display(Name = "Company name")] public string? CompanyName { get; set; }
    [StringLength(300)] public string? Address { get; set; }
    [StringLength(15), Display(Name = "GST number")] public string? GstNumber { get; set; }
}

public class ChangePasswordForm
{
    [Required, DataType(DataType.Password), Display(Name = "Current password")] public string CurrentPassword { get; set; } = "";
    [Required, DataType(DataType.Password), StringLength(100, MinimumLength = 8), Display(Name = "New password")] public string NewPassword { get; set; } = "";
    [Required, DataType(DataType.Password), Compare(nameof(NewPassword)), Display(Name = "Confirm new password")] public string ConfirmPassword { get; set; } = "";
}
