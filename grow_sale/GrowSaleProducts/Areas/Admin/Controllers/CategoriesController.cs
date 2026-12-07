using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = "Admin")]
public class CategoriesController(ApplicationDbContext db) : Controller
{
    public async Task<IActionResult> Index()
    {
        var categories = await db.ServiceCategories.AsNoTracking()
            .OrderBy(category => category.Name)
            .Select(category => new CategoryListItem(category, category.Services.Count))
            .ToListAsync();
        return View(categories);
    }

    [HttpGet]
    public IActionResult Create() => View(new ServiceCategory());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ServiceCategory category)
    {
        category.Slug = NormalizeSlug(string.IsNullOrWhiteSpace(category.Slug) ? category.Name : category.Slug);
        if (await db.ServiceCategories.AnyAsync(item => item.Slug == category.Slug))
            ModelState.AddModelError(nameof(category.Slug), "A category with this URL slug already exists.");

        if (!ModelState.IsValid) return View(category);
        db.ServiceCategories.Add(category);
        await db.SaveChangesAsync();
        TempData["Success"] = $"Category '{category.Name}' created successfully.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var category = await db.ServiceCategories.FindAsync(id);
        return category is null ? NotFound() : View(category);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, ServiceCategory form)
    {
        if (id != form.Id) return BadRequest();
        var category = await db.ServiceCategories.FindAsync(id);
        if (category is null) return NotFound();

        form.Slug = NormalizeSlug(string.IsNullOrWhiteSpace(form.Slug) ? form.Name : form.Slug);
        if (await db.ServiceCategories.AnyAsync(item => item.Id != id && item.Slug == form.Slug))
            ModelState.AddModelError(nameof(form.Slug), "Another category already uses this URL slug.");
        if (!ModelState.IsValid) return View(form);

        category.Name = form.Name;
        category.Slug = form.Slug;
        category.Description = form.Description;
        await db.SaveChangesAsync();
        TempData["Success"] = $"Category '{category.Name}' updated successfully.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var category = await db.ServiceCategories.Include(item => item.Services).FirstOrDefaultAsync(item => item.Id == id);
        if (category is null) return NotFound();
        if (category.Services.Count > 0)
        {
            TempData["Error"] = $"Cannot delete '{category.Name}' while it contains services. Move or delete those services first.";
            return RedirectToAction(nameof(Index));
        }

        db.ServiceCategories.Remove(category);
        await db.SaveChangesAsync();
        TempData["Success"] = $"Category '{category.Name}' deleted.";
        return RedirectToAction(nameof(Index));
    }

    private static string NormalizeSlug(string value)
    {
        var chars = value.Trim().ToLowerInvariant().Select(character => char.IsLetterOrDigit(character) ? character : '-').ToArray();
        return string.Join('-', new string(chars).Split('-', StringSplitOptions.RemoveEmptyEntries));
    }

    public sealed record CategoryListItem(ServiceCategory Category, int ServiceCount);
}
