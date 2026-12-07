using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using GrowSaleProducts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Areas.Customer.Controllers;

// Every query is filtered by the logged-in user, so nobody can reach another customer's design.
[Area("Customer"), Authorize(Roles = AppRoles.Customer)]
public class DesignsController(ApplicationDbContext db, DesignStudioService studio) : Controller
{
    public async Task<IActionResult> Index(string? status)
    {
        var userId = User.UserId();
        var all = await db.CustomerDesigns.AsNoTracking().Include(x => x.Category)
            .Where(x => x.CustomerUserId == userId).OrderByDescending(x => x.UpdatedAt).ToListAsync();

        var designIds = all.Select(x => x.Id).ToList();
        var checks = await db.DesignAnalyses.AsNoTracking().Where(x => x.OwnerUserId == userId && x.CustomerDesignId != null && designIds.Contains(x.CustomerDesignId.Value))
            .OrderByDescending(x => x.Id).Select(x => new { x.Id, x.CustomerDesignId, x.AnalysisStatus }).ToListAsync();

        ViewBag.Counts = DesignStatuses.All.ToDictionary(value => value, value => all.Count(x => x.Status == value));
        ViewBag.Status = DesignStatuses.All.Contains(status) ? status : null;
        ViewBag.LatestChecks = checks.GroupBy(x => x.CustomerDesignId!.Value).ToDictionary(group => group.Key, group => (group.First().Id, group.First().AnalysisStatus));
        ViewBag.RecentChecks = await db.DesignAnalyses.AsNoTracking().Where(x => x.OwnerUserId == userId && x.CustomerDesignId == null)
            .OrderByDescending(x => x.Id).Take(5).ToListAsync();
        return View(DesignStatuses.All.Contains(status) ? all.Where(x => x.Status == status).ToList() : all);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Duplicate(int id)
    {
        var design = await MyDesign(id);
        if (design is null) return NotFound();
        var copy = await studio.CopyAsync(design, Shorten($"{design.DesignName} (copy)"), asRevision: false);
        TempData["Success"] = $"Created \"{copy.DesignName}\".";
        return RedirectToAction(nameof(Index));
    }

    // An approved or submitted design stays exactly as it is. Changes go on a new draft that remembers where it came from.
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Revise(int id)
    {
        var design = await MyDesign(id);
        if (design is null) return NotFound();
        if (design.IsEditable) return RedirectToAction("Editor", "DesignStudio", new { area = "", id });

        var copy = await studio.CopyAsync(design, Shorten($"{design.DesignName} (revision {design.Revision + 1})"), asRevision: true);
        TempData["Success"] = $"Created revision {copy.Revision}. Your original stays as it was.";
        return RedirectToAction("Editor", "DesignStudio", new { area = "", id = copy.Id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var design = await MyDesign(id);
        if (design is null) return NotFound();
        if (!design.IsEditable)
        {
            TempData["Error"] = "This design is part of a printing request, so it is kept with your order.";
            return RedirectToAction(nameof(Index));
        }

        await studio.DeleteDesignFilesAsync(design);
        db.CustomerDesigns.Remove(design);
        await db.SaveChangesAsync();
        TempData["Success"] = $"Deleted \"{design.DesignName}\".";
        return RedirectToAction(nameof(Index));
    }

    private Task<CustomerDesign?> MyDesign(int id)
    {
        var userId = User.UserId();
        return db.CustomerDesigns.FirstOrDefaultAsync(x => x.Id == id && x.CustomerUserId == userId);
    }

    private static string Shorten(string name) => name.Length <= 120 ? name : name[..120];
}
