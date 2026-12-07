using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Services;

// The rules for urgent printing, all driven by the settings the admin controls.
public class ExpressPrintingService(ApplicationDbContext db)
{
    // Sorted in C#, because SQLite cannot order by a decimal column.
    public async Task<List<ExpressPrintingSetting>> GetSettingsAsync() =>
        (await db.ExpressPrintingSettings.AsNoTracking().ToListAsync()).OrderBy(x => Array.IndexOf(PrintPriorities.All, x.PriorityType)).ToList();

    public Task<ExpressPrintingSetting?> GetSettingAsync(string? priority) =>
        db.ExpressPrintingSettings.AsNoTracking().FirstOrDefaultAsync(x => x.PriorityType == priority);

    // Standard is always free. An urgent tier with no settings row is treated as not offered.
    public async Task<decimal> ChargePercentAsync(string priority)
    {
        if (!PrintPriorities.IsUrgent(priority)) return 0;
        return (await GetSettingAsync(priority))?.ChargePercent ?? 0;
    }

    public async Task<bool> IsAtCapacityAsync(ExpressPrintingSetting setting)
    {
        if (setting.MaxActiveOrders <= 0) return false;
        var label = OrderPriorities.FromPrintPriority(setting.PriorityType);
        var open = await db.Orders.CountAsync(x => x.Priority == label && x.Stage != OrderStages.Delivered && x.Stage != OrderStages.Cancelled);
        return open >= setting.MaxActiveOrders;
    }

    // The tiers a customer can choose right now.
    public async Task<List<ExpressPrintingSetting>> AvailableAsync()
    {
        var available = new List<ExpressPrintingSetting>();
        foreach (var setting in await GetSettingsAsync())
            if (setting.IsEnabled && !await IsAtCapacityAsync(setting)) available.Add(setting);
        return available;
    }

    // Checked on the server when the enquiry is posted, whatever the page showed.
    public async Task<Dictionary<string, string>> ValidateRequestAsync(Enquiry enquiry)
    {
        var errors = new Dictionary<string, string>();
        if (!PrintPriorities.All.Contains(enquiry.PriorityType))
        {
            errors[nameof(Enquiry.PriorityType)] = "Please choose a valid printing priority.";
            return errors;
        }
        if (!PrintPriorities.IsUrgent(enquiry.PriorityType)) return errors;

        var setting = await GetSettingAsync(enquiry.PriorityType);
        if (setting is null || !setting.IsEnabled)
        {
            errors[nameof(Enquiry.PriorityType)] = $"{enquiry.PriorityType} printing is not available at the moment.";
            return errors;
        }
        if (await IsAtCapacityAsync(setting))
        {
            errors[nameof(Enquiry.PriorityType)] = $"{enquiry.PriorityType} printing is fully booked at the moment. Please choose another option or contact us.";
            return errors;
        }

        if (enquiry.RequestedCompletionDate is not { } required)
        {
            errors[nameof(Enquiry.RequestedCompletionDate)] = "Please choose the date you need this completed by.";
        }
        else
        {
            var earliest = DateTime.Today.AddDays(setting.MinimumLeadDays);
            if (required.Date < earliest)
                errors[nameof(Enquiry.RequestedCompletionDate)] = $"The earliest date for {enquiry.PriorityType} printing is {earliest:dd MMM yyyy}.";
            else if (required.DayOfWeek == DayOfWeek.Sunday && !setting.AllowSundayCompletion)
                errors[nameof(Enquiry.RequestedCompletionDate)] = "We are closed on Sundays. Please choose another date.";
        }
        if (enquiry.PreferredPickupDate is { } pickup && pickup.Date < DateTime.Today)
            errors[nameof(Enquiry.PreferredPickupDate)] = "The pickup date cannot be in the past.";
        if (enquiry.RequiredQuantity is null)
            errors[nameof(Enquiry.RequiredQuantity)] = "Please tell us how many you need.";
        return errors;
    }

    // Applies an admin decision to any draft quotation, so nothing already sent to a customer ever changes.
    public async Task ApplyToDraftQuotationsAsync(int enquiryId, string priority)
    {
        var percent = await ChargePercentAsync(priority);
        var drafts = await db.Quotations.Where(x => x.EnquiryId == enquiryId && x.Status == QuoteStatuses.Draft).ToListAsync();
        foreach (var draft in drafts)
        {
            draft.PriorityType = priority;
            draft.ExpressChargePercent = percent;
        }
        await db.SaveChangesAsync();
    }
}
