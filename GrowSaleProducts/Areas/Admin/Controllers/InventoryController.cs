using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using GrowSaleProducts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = AppRoles.AllStaff)]
public class InventoryController(ApplicationDbContext db, AuditService audit) : Controller
{
    public async Task<IActionResult> Index()
    {
        var materials = await db.Materials.AsNoTracking().OrderBy(x => x.Name).ToListAsync();
        // Low stock first: those are the rows someone needs to act on.
        return View(materials.OrderByDescending(x => x.IsLow).ThenBy(x => x.Name).ToList());
    }

    [HttpGet, Authorize(Roles = AppRoles.Admin)]
    public IActionResult Create(int? orderId)
    {
        ViewBag.OrderId = orderId;
        return View("Form", new Material());
    }

    // orderId is set when the admin came from a job, so they can go straight back to it.
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> Create(Material material, int? orderId)
    {
        if (!ModelState.IsValid)
        {
            ViewBag.OrderId = orderId;
            return View("Form", material);
        }
        material.Id = 0;
        db.Materials.Add(material);
        await db.SaveChangesAsync();
        await audit.LogAsync("Added material", nameof(Material), material.Id, material.Name);
        TempData["Success"] = $"{material.Name} added.";
        return orderId.HasValue ? RedirectToAction("Details", "Orders", new { id = orderId }) : RedirectToAction(nameof(Index));
    }

    [HttpGet, Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> Edit(int id)
    {
        var material = await db.Materials.FindAsync(id);
        return material is null ? NotFound() : View("Form", material);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> Edit(int id, Material form)
    {
        var material = await db.Materials.FindAsync(id);
        if (material is null) return NotFound();
        if (!ModelState.IsValid) return View("Form", form);

        // Stock changes only through movements, so the history always adds up.
        material.Name = form.Name;
        material.Unit = form.Unit;
        material.ReorderLevel = form.ReorderLevel;
        material.CostPerUnit = form.CostPerUnit;
        await db.SaveChangesAsync();
        await audit.LogAsync("Edited material", nameof(Material), id, material.Name);
        TempData["Success"] = $"{material.Name} updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Adjust(int id, bool isStockIn, decimal quantity, string? note)
    {
        var material = await db.Materials.FindAsync(id);
        if (material is null) return NotFound();
        if (quantity <= 0 || (!isStockIn && quantity > material.QuantityInStock))
        {
            TempData["Error"] = $"Enter a quantity above 0. Only {material.QuantityInStock:0.##} {material.Unit} of {material.Name} is in stock.";
            return RedirectToAction(nameof(Index));
        }

        material.QuantityInStock += isStockIn ? quantity : -quantity;
        db.StockMovements.Add(new StockMovement { MaterialId = id, IsStockIn = isStockIn, Quantity = quantity, Note = note, RecordedBy = User.Identity?.Name });
        await db.SaveChangesAsync();
        await audit.LogAsync(isStockIn ? "Stock in" : "Stock out", nameof(Material), id, $"{quantity:0.##} {material.Unit} of {material.Name}");
        TempData["Success"] = $"{material.Name} is now {material.QuantityInStock:0.##} {material.Unit}.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> History(int id)
    {
        var material = await db.Materials.AsNoTracking()
            .Include(x => x.Movements).ThenInclude(x => x.Order)
            .FirstOrDefaultAsync(x => x.Id == id);
        return material is null ? NotFound() : View(material);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> Delete(int id)
    {
        var material = await db.Materials.Include(x => x.Movements).FirstOrDefaultAsync(x => x.Id == id);
        if (material is null) return NotFound();
        if (material.Movements.Count > 0)
        {
            TempData["Error"] = "This material has stock history, so it cannot be deleted.";
            return RedirectToAction(nameof(Index));
        }
        db.Materials.Remove(material);
        await db.SaveChangesAsync();
        await audit.LogAsync("Deleted material", nameof(Material), id, material.Name);
        TempData["Success"] = $"{material.Name} deleted.";
        return RedirectToAction(nameof(Index));
    }
}
