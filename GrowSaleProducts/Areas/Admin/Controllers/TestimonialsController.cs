using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = AppRoles.Admin)]
public class TestimonialsController(ApplicationDbContext db) : Controller
{
    public async Task<IActionResult> Index()
    {
        var testimonials = await db.Testimonials
            .AsNoTracking()
            .OrderByDescending(t => t.Id)
            .ToListAsync();
        return View(testimonials);
    }

    [HttpGet]
    public IActionResult Create()
    {
        return View(new Testimonial { Rating = 5, IsApproved = false });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Testimonial testimonial)
    {
        if (!ModelState.IsValid) return View(testimonial);
        db.Testimonials.Add(testimonial);
        await db.SaveChangesAsync();
        TempData["Success"] = "Customer testimonial added successfully.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var item = await db.Testimonials.FindAsync(id);
        if (item is null) return NotFound();
        return View(item);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, Testimonial form)
    {
        if (id != form.Id) return BadRequest();
        var item = await db.Testimonials.FindAsync(id);
        if (item is null) return NotFound();
        if (!ModelState.IsValid) return View(form);

        item.CustomerName = form.CustomerName;
        item.Company = form.Company;
        item.Message = form.Message;
        item.Rating = form.Rating;
        item.IsApproved = form.IsApproved;

        await db.SaveChangesAsync();
        TempData["Success"] = "Testimonial updated successfully.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleApproval(int id)
    {
        var item = await db.Testimonials.FindAsync(id);
        if (item is null) return NotFound();
        item.IsApproved = !item.IsApproved;
        await db.SaveChangesAsync();
        TempData["Success"] = $"Testimonial by {item.CustomerName} is now {(item.IsApproved ? "Approved" : "Pending")}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var item = await db.Testimonials.FindAsync(id);
        if (item is null) return NotFound();
        db.Testimonials.Remove(item);
        await db.SaveChangesAsync();
        TempData["Success"] = "Testimonial deleted successfully.";
        return RedirectToAction(nameof(Index));
    }
}
