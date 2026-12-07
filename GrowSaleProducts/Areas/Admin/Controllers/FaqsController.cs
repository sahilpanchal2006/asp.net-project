using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = "Admin")]
public class FaqsController(ApplicationDbContext db) : Controller
{
    public async Task<IActionResult> Index()
    {
        var faqs = await db.Faqs
            .AsNoTracking()
            .OrderBy(f => f.DisplayOrder)
            .ToListAsync();
        return View(faqs);
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var maxOrder = await db.Faqs.AnyAsync() ? await db.Faqs.MaxAsync(f => f.DisplayOrder) : 0;
        return View(new Faq { DisplayOrder = maxOrder + 1 });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Faq faq)
    {
        if (!ModelState.IsValid) return View(faq);
        db.Faqs.Add(faq);
        await db.SaveChangesAsync();
        TempData["Success"] = "FAQ item created successfully.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var faq = await db.Faqs.FindAsync(id);
        if (faq is null) return NotFound();
        return View(faq);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, Faq form)
    {
        if (id != form.Id) return BadRequest();
        var faq = await db.Faqs.FindAsync(id);
        if (faq is null) return NotFound();
        if (!ModelState.IsValid) return View(form);

        faq.Question = form.Question;
        faq.Answer = form.Answer;
        faq.DisplayOrder = form.DisplayOrder;

        await db.SaveChangesAsync();
        TempData["Success"] = "FAQ item updated successfully.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var faq = await db.Faqs.FindAsync(id);
        if (faq is null) return NotFound();
        db.Faqs.Remove(faq);
        await db.SaveChangesAsync();
        TempData["Success"] = "FAQ item deleted successfully.";
        return RedirectToAction(nameof(Index));
    }
}
