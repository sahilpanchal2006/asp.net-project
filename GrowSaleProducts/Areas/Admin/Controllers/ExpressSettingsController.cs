using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using GrowSaleProducts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = AppRoles.Admin)]
public class ExpressSettingsController(ApplicationDbContext db, ExpressPrintingService express, AuditService audit) : Controller
{
    public async Task<IActionResult> Index() => View(await express.GetSettingsAsync());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(int id, ExpressPrintingSetting form)
    {
        var setting = await db.ExpressPrintingSettings.FindAsync(id);
        if (setting is null) return NotFound();

        // PriorityType is not on the form: it identifies the row and never changes.
        ModelState.Remove(nameof(form.PriorityType));
        if (!ModelState.IsValid)
        {
            TempData["Error"] = string.Join(" ", ModelState.Values.SelectMany(x => x.Errors).Select(x => x.ErrorMessage));
            return RedirectToAction(nameof(Index));
        }

        setting.IsEnabled = form.IsEnabled;
        setting.ChargePercent = form.ChargePercent;
        setting.MinimumOrderAmount = form.MinimumOrderAmount;
        setting.EstimatedProcessingDays = form.EstimatedProcessingDays;
        setting.MinimumLeadDays = form.MinimumLeadDays;
        setting.MaxActiveOrders = form.MaxActiveOrders;
        setting.AllowSundayCompletion = form.AllowSundayCompletion;
        setting.Description = form.Description;
        await db.SaveChangesAsync();
        await audit.LogAsync("Updated express settings", nameof(ExpressPrintingSetting), setting.PriorityType,
            $"Enabled: {setting.IsEnabled}, charge: {setting.ChargePercent:0.##}%, minimum: {setting.MinimumOrderAmount:0.##}");
        TempData["Success"] = $"{setting.PriorityType} settings saved. Quotations already sent keep the price they were sent with.";
        return RedirectToAction(nameof(Index));
    }
}
