using System.Security.Claims;
using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Services;

// The business rules of a job live here, so the staff pages and the customer
// portal cannot disagree about what is allowed.
public class OrderWorkflowService(ApplicationDbContext db, NotificationService notifications, AuditService audit, IWebHostEnvironment environment)
{
    private static readonly HashSet<string> ProofExtensions = new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".webp", ".pdf" };
    public const long MaxProofSize = 10 * 1024 * 1024;

    // A staff member can open a job only if their role allows it or it is assigned to them.
    public static bool CanAccess(ClaimsPrincipal user, Order order)
    {
        if (user.IsInRole(AppRoles.Admin)) return true;
        var userId = user.UserId();
        return user.IsDesignAndProduction() && (order.DesignerId == userId || order.ProductionStaffId == userId || (string.IsNullOrEmpty(order.DesignerId) && string.IsNullOrEmpty(order.ProductionStaffId)));
    }

    // Which stages this person may move the job to from where it is now. A job moves one step at a
    // time and nobody can jump ahead or back, apart from the two real rework loops. Delivered and
    // Cancelled are final. Uploading a proof moves In Design on, and a customer with a login answers
    // their own proof. The admin starts the job, hands it over, and alone can cancel it.
    public static string[] AllowedStages(ClaimsPrincipal user, Order order)
    {
        if (!order.IsOpen || !user.IsStaff()) return [];
        string[] work = order.Stage switch
        {
            OrderStages.ProofApproval when order.CustomerUserId is null => [OrderStages.AwaitingPayment, OrderStages.InDesign],
            OrderStages.InProduction => [OrderStages.QualityCheck],
            OrderStages.QualityCheck => [OrderStages.Ready, OrderStages.InProduction],
            _ => []
        };
        if (!user.IsInRole(AppRoles.Admin)) return work;

        string[] adminOnly = order.Stage switch
        {
            OrderStages.Confirmed => [OrderStages.InDesign],
            // Normally a payment releases the job. This is the admin's choice to trust a customer.
            OrderStages.AwaitingPayment => [OrderStages.InProduction],
            OrderStages.Ready => [OrderStages.Delivered],
            _ => []
        };
        return [.. work, .. adminOnly, OrderStages.Cancelled];
    }

    public static bool CanUploadProof(Order order) => order.Stage == OrderStages.InDesign;

    public static bool CanRecordMaterials(Order order) => order.Stage is OrderStages.InProduction or OrderStages.QualityCheck;

    // Accepting does not start the job: the admin converts the quotation to an order next.
    public async Task AcceptQuotationAsync(Quotation quotation, string? customerResponse)
    {
        quotation.Status = QuoteStatuses.Accepted;
        quotation.CustomerResponse = customerResponse;
        await db.SaveChangesAsync();
        await SyncEnquiryStatusAsync(quotation.EnquiryId);
        await notifications.NotifyRoleAsync(AppRoles.Admin, "Quotation accepted",
            $"{quotation.ClientName} accepted quotation {quotation.QuoteNumber}. Convert it to an order.", $"/Admin/Quotations/Details/{quotation.Id}");
    }

    public async Task SyncEnquiryStatusAsync(int? enquiryId)
    {
        var enquiry = enquiryId.HasValue ? await db.Enquiries.FindAsync(enquiryId.Value) : null;
        if (enquiry is null) return;
        var quotations = await db.Quotations.Include(x => x.Order).Where(x => x.EnquiryId == enquiry.Id).ToListAsync();
        enquiry.Status = EnquiryStatuses.Derive(enquiry.Status, quotations);
        await db.SaveChangesAsync();
    }

    // One quotation at a time per enquiry: a new one is allowed only once the last was rejected or ran out.
    public async Task<string?> NewQuotationErrorAsync(int enquiryId, int? exceptQuotationId = null)
    {
        var status = await db.Enquiries.Where(x => x.Id == enquiryId).Select(x => x.Status).FirstOrDefaultAsync();
        if (status is EnquiryStatuses.Closed or EnquiryStatuses.Completed) return "This enquiry is finished, so it cannot have another quotation.";
        var others = await db.Quotations.AsNoTracking().Where(x => x.EnquiryId == enquiryId && x.Id != exceptQuotationId).ToListAsync();
        if (others.Any(x => x.Status == QuoteStatuses.Accepted)) return "The customer has already accepted a quotation for this enquiry.";
        if (others.Any(x => x.Status == QuoteStatuses.Sent && !x.IsExpired)) return "A quotation is already with the customer. Wait for their answer first.";
        return null;
    }

    public async Task<Order> CreateFromQuotationAsync(Quotation quotation, string createdBy)
    {
        // An urgent enquiry's dates travel with the job. Priority and charge come from the quotation
        // the customer accepted, so the order always matches the price they agreed to.
        var enquiry = quotation.EnquiryId.HasValue ? await db.Enquiries.AsNoTracking().FirstOrDefaultAsync(x => x.Id == quotation.EnquiryId) : null;
        var isUrgent = PrintPriorities.IsUrgent(quotation.PriorityType);
        var requested = isUrgent ? enquiry?.RequestedCompletionDate : null;
        var confirmed = isUrgent ? enquiry?.ConfirmedCompletionDate : null;

        var order = new Order
        {
            // A unique placeholder, because the real number uses the database Id.
            OrderNumber = Guid.NewGuid().ToString("N"),
            QuotationId = quotation.Id,
            CustomerUserId = quotation.CustomerUserId,
            Title = quotation.Items.Count == 1 ? quotation.Items[0].Description : $"{quotation.Items[0].Description} + {quotation.Items.Count - 1} more",
            ClientName = quotation.ClientName,
            ClientPhone = quotation.ClientPhone,
            ClientEmail = quotation.ClientEmail,
            Amount = quotation.TaxableAmount,
            GstPercent = quotation.GstPercent,
            Priority = OrderPriorities.FromPrintPriority(quotation.PriorityType),
            ExpressCharge = quotation.ExpressCharge,
            ExpressChargePercent = quotation.ExpressChargePercent,
            RequestedCompletionDate = requested,
            ConfirmedCompletionDate = confirmed,
            DueDate = confirmed ?? requested ?? DateTime.Today.AddDays(10)
        };
        order.History.Add(new OrderStageHistory { Stage = OrderStages.Confirmed, Note = $"Created from quotation {quotation.QuoteNumber}", ChangedBy = createdBy });
        db.Orders.Add(order);
        await db.SaveChangesAsync();

        order.OrderNumber = $"ORD-{order.CreatedAt:yyyy}-{order.Id:D4}";
        await db.SaveChangesAsync();

        await SyncDesignStatusAsync(order);
        await SyncEnquiryStatusAsync(quotation.EnquiryId);
        await audit.LogAsync("Created order", nameof(Order), order.OrderNumber, $"From quotation {quotation.QuoteNumber}");
        await notifications.NotifyAsync(order.CustomerUserId, "Order confirmed", $"Your order {order.OrderNumber} has been confirmed.", $"/Customer/Orders/Details/{order.Id}");
        return order;
    }

    public async Task ChangeStageAsync(Order order, string stage, string? note, string changedBy)
    {
        // A proof answered outside the portal must not stay waiting for the customer.
        if (order.Stage == OrderStages.ProofApproval && stage is OrderStages.AwaitingPayment or OrderStages.InDesign)
        {
            foreach (var proof in await db.DesignProofs.Where(x => x.OrderId == order.Id && x.Status == ProofStatuses.Pending).ToListAsync())
            {
                proof.Status = stage == OrderStages.AwaitingPayment ? ProofStatuses.Approved : ProofStatuses.ChangesRequested;
                proof.CustomerFeedback = note;
                proof.ReviewedAt = DateTime.Now;
            }
        }

        var released = order.Stage == OrderStages.AwaitingPayment && stage == OrderStages.InProduction;
        order.Stage = stage;
        db.OrderStageHistories.Add(new OrderStageHistory { OrderId = order.Id, Stage = stage, Note = note, ChangedBy = changedBy });

        await db.SaveChangesAsync();
        await SyncDesignStatusAsync(order);
        // Delivering or cancelling the job also finishes the enquiry that started it.
        await SyncEnquiryStatusAsync(await db.Quotations.Where(x => x.Id == order.QuotationId).Select(x => x.EnquiryId).FirstOrDefaultAsync());

        await audit.LogAsync("Changed order stage", nameof(Order), order.OrderNumber, stage);
        await notifications.NotifyAsync(order.CustomerUserId, "Order update", $"Order {order.OrderNumber} is now: {stage}.", $"/Customer/Orders/Details/{order.Id}");

        if (released)
            await notifications.NotifyAsync(order.ProductionStaffId ?? order.DesignerId, "Ready for production", $"Order {order.OrderNumber} can go into production.", $"/Admin/Orders/Details/{order.Id}");
        if (stage == OrderStages.AwaitingPayment)
        {
            await EnsureInvoiceAsync(order);
            await ReleaseIfPaidAsync(order);
        }
    }

    // An invoice copies the order's amounts once, so it never changes afterwards.
    public async Task<Invoice> EnsureInvoiceAsync(Order order)
    {
        var existing = await db.Invoices.FirstOrDefaultAsync(x => x.OrderId == order.Id);
        if (existing is not null) return existing;

        var invoice = new Invoice
        {
            // A unique placeholder, because the real number uses the database Id.
            InvoiceNumber = Guid.NewGuid().ToString("N"),
            OrderId = order.Id,
            Amount = order.Amount,
            GstPercent = order.GstPercent,
            GstAmount = order.GstAmount,
            Total = order.Total
        };
        db.Invoices.Add(invoice);
        await db.SaveChangesAsync();
        invoice.InvoiceNumber = $"INV-{invoice.IssueDate:yyyy}-{invoice.Id:D4}";
        await db.SaveChangesAsync();

        await audit.LogAsync("Created invoice", nameof(Invoice), invoice.InvoiceNumber, order.OrderNumber);
        await notifications.NotifyAsync(order.CustomerUserId, "Invoice issued", $"Invoice {invoice.InvoiceNumber} was issued for order {order.OrderNumber}.", $"/Customer/Orders/Details/{order.Id}");
        return invoice;
    }

    // Enough money received moves the job into printing by itself, however it was paid.
    public async Task ReleaseIfPaidAsync(Order order)
    {
        if (order.Stage != OrderStages.AwaitingPayment) return;
        var invoice = await db.Invoices.AsNoTracking().Include(x => x.Payments).FirstOrDefaultAsync(x => x.OrderId == order.Id);
        if (invoice is null || invoice.PaidAmount < order.RequiredBeforePrinting(invoice.Total)) return;
        await ChangeStageAsync(order, OrderStages.InProduction, "Payment received", "System");
    }

    // Keeps a Design Studio design's status in step with the job printing it.
    private async Task SyncDesignStatusAsync(Order order)
    {
        if (!order.QuotationId.HasValue) return;
        var design = await db.Quotations.Where(x => x.Id == order.QuotationId).Select(x => x.Enquiry!.CustomerDesign).FirstOrDefaultAsync();
        if (design is null) return;
        var status = order.Stage switch
        {
            OrderStages.AwaitingPayment or OrderStages.InProduction or OrderStages.QualityCheck or OrderStages.Ready or OrderStages.Delivered => DesignStatuses.Approved,
            OrderStages.Cancelled => DesignStatuses.Rejected,
            _ => DesignStatuses.UnderReview
        };
        if (design.Status == status) return;
        design.Status = status;
        design.UpdatedAt = DateTime.Now;
        await db.SaveChangesAsync();
    }

    public static async Task<string?> ValidateProofFileAsync(IFormFile? file)
    {
        if (file is null || file.Length == 0) return "Choose a proof file to upload.";
        if (!ProofExtensions.Contains(Path.GetExtension(file.FileName))) return "Proofs must be JPG, PNG, WEBP or PDF files.";
        if (file.Length > MaxProofSize) return "Proof files must be 10 MB or smaller.";
        var (_, error) = await UploadInspector.InspectAsync(file, UploadInspector.AllFormats, MaxProofSize);
        return error;
    }

    public async Task<string> SaveProofFileAsync(IFormFile file)
    {
        var directory = ProofDirectory();
        Directory.CreateDirectory(directory);
        // A GUID name means the customer's original file name is never trusted.
        var fileName = $"{Guid.NewGuid():N}{Path.GetExtension(file.FileName).ToLowerInvariant()}";
        await using var stream = File.Create(Path.Combine(directory, fileName));
        await file.CopyToAsync(stream);
        return fileName;
    }

    // Outside wwwroot, so a proof can only be reached through a controller that checks access.
    public string ProofDirectory() => Path.Combine(environment.ContentRootPath, "uploads", "proofs");

    public string? ProofPath(string fileName)
    {
        var path = Path.Combine(ProofDirectory(), Path.GetFileName(fileName));
        return File.Exists(path) ? path : null;
    }
}
