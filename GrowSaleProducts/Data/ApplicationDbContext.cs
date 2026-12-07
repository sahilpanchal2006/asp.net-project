using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using GrowSaleProducts.Models;

namespace GrowSaleProducts.Data;

public class ApplicationDbContext : IdentityDbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<ServiceCategory> ServiceCategories => Set<ServiceCategory>();
    public DbSet<ServiceItem> ServiceItems => Set<ServiceItem>();
    public DbSet<PortfolioWork> PortfolioWorks => Set<PortfolioWork>();
    public DbSet<Enquiry> Enquiries => Set<Enquiry>();
    public DbSet<Testimonial> Testimonials => Set<Testimonial>();
    public DbSet<Faq> Faqs => Set<Faq>();
    public DbSet<UserProfile> UserProfiles => Set<UserProfile>();
    public DbSet<Quotation> Quotations => Set<Quotation>();
    public DbSet<QuotationItem> QuotationItems => Set<QuotationItem>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderStageHistory> OrderStageHistories => Set<OrderStageHistory>();
    public DbSet<DesignProof> DesignProofs => Set<DesignProof>();
    public DbSet<OrderMessage> OrderMessages => Set<OrderMessage>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<OnlinePayment> OnlinePayments => Set<OnlinePayment>();
    public DbSet<Material> Materials => Set<Material>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<DesignCategory> DesignCategories => Set<DesignCategory>();
    public DbSet<DesignTemplate> DesignTemplates => Set<DesignTemplate>();
    public DbSet<CustomerDesign> CustomerDesigns => Set<CustomerDesign>();
    public DbSet<DesignAsset> DesignAssets => Set<DesignAsset>();
    public DbSet<DesignAnalysis> DesignAnalyses => Set<DesignAnalysis>();
    public DbSet<ExpressPrintingSetting> ExpressPrintingSettings => Set<ExpressPrintingSetting>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Business documents must survive: accounts are deactivated, never deleted,
        // so every link to a user is Restrict instead of the usual cascade.
        builder.Entity<UserProfile>().HasOne(x => x.User).WithOne().HasForeignKey<UserProfile>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<Enquiry>().HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerUserId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<Enquiry>().HasOne(x => x.AssignedTo).WithMany().HasForeignKey(x => x.AssignedToUserId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<Quotation>().HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerUserId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<Order>().HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerUserId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<Order>().HasOne(x => x.Designer).WithMany().HasForeignKey(x => x.DesignerId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<Order>().HasOne(x => x.ProductionStaff).WithMany().HasForeignKey(x => x.ProductionStaffId).OnDelete(DeleteBehavior.Restrict);

        // Deleting an enquiry keeps any quotation already made from it.
        builder.Entity<Quotation>().HasOne(x => x.Enquiry).WithMany().HasForeignKey(x => x.EnquiryId).OnDelete(DeleteBehavior.SetNull);

        // One quotation becomes at most one order, and one order has at most one invoice.
        builder.Entity<Order>().HasOne(x => x.Quotation).WithOne(x => x.Order).HasForeignKey<Order>(x => x.QuotationId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<Invoice>().HasOne(x => x.Order).WithOne(x => x.Invoice).HasForeignKey<Invoice>(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);

        builder.Entity<QuotationItem>().HasOne(x => x.ServiceItem).WithMany().HasForeignKey(x => x.ServiceItemId).OnDelete(DeleteBehavior.SetNull);
        builder.Entity<StockMovement>().HasOne(x => x.Order).WithMany(x => x.MaterialsUsed).HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<Testimonial>().HasOne(x => x.Order).WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.SetNull);

        builder.Entity<Quotation>().HasIndex(x => x.QuoteNumber).IsUnique();
        builder.Entity<Order>().HasIndex(x => x.OrderNumber).IsUnique();
        builder.Entity<Invoice>().HasIndex(x => x.InvoiceNumber).IsUnique();
        // Unique, so one online payment can never be written to the books twice.
        builder.Entity<OnlinePayment>().HasOne(x => x.Invoice).WithMany().HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<OnlinePayment>().HasIndex(x => x.GatewayOrderId).IsUnique();
        builder.Entity<Payment>().HasOne(x => x.OnlinePayment).WithOne().HasForeignKey<Payment>(x => x.OnlinePaymentId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<Notification>().HasIndex(x => new { x.UserId, x.IsRead });

        // Design Studio. A template or category can go away without touching a customer's saved work.
        builder.Entity<DesignCategory>().HasIndex(x => x.Slug).IsUnique();
        builder.Entity<DesignCategory>().HasOne(x => x.ServiceCategory).WithMany().HasForeignKey(x => x.ServiceCategoryId).OnDelete(DeleteBehavior.SetNull);
        builder.Entity<DesignTemplate>().HasOne(x => x.Category).WithMany(x => x.Templates).HasForeignKey(x => x.DesignCategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<DesignTemplate>().HasOne(x => x.ServiceItem).WithMany().HasForeignKey(x => x.ServiceItemId).OnDelete(DeleteBehavior.SetNull);
        builder.Entity<CustomerDesign>().HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerUserId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<CustomerDesign>().HasOne(x => x.Template).WithMany().HasForeignKey(x => x.TemplateId).OnDelete(DeleteBehavior.SetNull);
        builder.Entity<CustomerDesign>().HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.SetNull);
        builder.Entity<CustomerDesign>().HasOne(x => x.ParentDesign).WithMany().HasForeignKey(x => x.ParentDesignId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<CustomerDesign>().HasIndex(x => new { x.CustomerUserId, x.Status });
        builder.Entity<DesignAsset>().HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerUserId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<DesignAnalysis>().HasOne(x => x.Owner).WithMany().HasForeignKey(x => x.OwnerUserId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<DesignAnalysis>().HasOne(x => x.CustomerDesign).WithMany().HasForeignKey(x => x.CustomerDesignId).OnDelete(DeleteBehavior.SetNull);
        builder.Entity<DesignAnalysis>().HasOne(x => x.Enquiry).WithMany().HasForeignKey(x => x.EnquiryId).OnDelete(DeleteBehavior.SetNull);
        builder.Entity<DesignAnalysis>().HasOne(x => x.ServiceCategory).WithMany().HasForeignKey(x => x.ServiceCategoryId).OnDelete(DeleteBehavior.SetNull);
        builder.Entity<DesignAnalysis>().HasOne(x => x.ServiceItem).WithMany().HasForeignKey(x => x.ServiceItemId).OnDelete(DeleteBehavior.SetNull);
        builder.Entity<Enquiry>().HasOne(x => x.CustomerDesign).WithMany().HasForeignKey(x => x.CustomerDesignId).OnDelete(DeleteBehavior.SetNull);
        builder.Entity<ExpressPrintingSetting>().HasIndex(x => x.PriorityType).IsUnique();
    }
}
