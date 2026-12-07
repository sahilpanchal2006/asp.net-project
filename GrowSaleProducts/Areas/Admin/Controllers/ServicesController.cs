using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using GrowSaleProducts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = "Admin")]
public class ServicesController(ApplicationDbContext db, IWebHostEnvironment env) : Controller
{
    private static readonly HashSet<string> AllowedImageExtensions = new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".webp" };
    private const long MaxImageSize = 10 * 1024 * 1024;
    public async Task<IActionResult> Index()
    {
        var services = await db.ServiceItems
            .AsNoTracking()
            .Include(s => s.Category)
            .OrderBy(s => s.CategoryId)
            .ThenBy(s => s.Title)
            .ToListAsync();
        return View(services);
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        await LoadCategories();
        return View(new ServiceItem { PricingType = "Request for Price", ImagePath = "/images/placeholder-print.svg" });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ServiceItem service, IFormFile? imageFile)
    {
        if (!ValidateImage(imageFile))
        {
            await LoadCategories();
            return View(service);
        }
        if (string.IsNullOrWhiteSpace(service.Slug))
        {
            service.Slug = string.Join("-", service.Title.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }

        if (await db.ServiceItems.AnyAsync(s => s.Slug == service.Slug))
        {
            ModelState.AddModelError(nameof(service.Slug), "A service with this slug already exists.");
        }
        if (!await db.ServiceCategories.AnyAsync(category => category.Id == service.CategoryId))
        {
            ModelState.AddModelError(nameof(service.CategoryId), "Choose a valid category.");
        }

        if (!ModelState.IsValid)
        {
            await LoadCategories();
            return View(service);
        }

        if (imageFile is { Length: > 0 }) service.ImagePath = await SaveImageAsync(imageFile);
        db.ServiceItems.Add(service);
        await db.SaveChangesAsync();
        TempData["Success"] = $"Service '{service.Title}' created successfully.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var service = await db.ServiceItems.FindAsync(id);
        if (service is null) return NotFound();
        await LoadCategories();
        return View(service);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, ServiceItem form, IFormFile? imageFile)
    {
        if (id != form.Id) return BadRequest();
        var service = await db.ServiceItems.FindAsync(id);
        if (service is null) return NotFound();

        if (!ValidateImage(imageFile))
        {
            await LoadCategories();
            return View(form);
        }

        if (string.IsNullOrWhiteSpace(form.Slug))
        {
            form.Slug = string.Join("-", form.Title.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }

        if (await db.ServiceItems.AnyAsync(s => s.Slug == form.Slug && s.Id != id))
        {
            ModelState.AddModelError(nameof(form.Slug), "Another service already uses this slug.");
        }
        if (!await db.ServiceCategories.AnyAsync(category => category.Id == form.CategoryId))
        {
            ModelState.AddModelError(nameof(form.CategoryId), "Choose a valid category.");
        }

        if (!ModelState.IsValid)
        {
            await LoadCategories();
            return View(form);
        }

        service.Title = form.Title;
        service.Slug = form.Slug;
        service.CategoryId = form.CategoryId;
        service.ShortDescription = form.ShortDescription;
        service.FullDescription = form.FullDescription;
        service.IsFeatured = form.IsFeatured;
        service.PricingType = form.PricingType;
        if (imageFile is { Length: > 0 }) service.ImagePath = await SaveImageAsync(imageFile);
        else service.ImagePath = string.IsNullOrWhiteSpace(form.ImagePath) ? "/images/placeholder-print.svg" : form.ImagePath;

        await db.SaveChangesAsync();
        TempData["Success"] = $"Service '{service.Title}' updated successfully.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleFeatured(int id)
    {
        var service = await db.ServiceItems.FindAsync(id);
        if (service is null) return NotFound();
        service.IsFeatured = !service.IsFeatured;
        await db.SaveChangesAsync();
        TempData["Success"] = $"Service '{service.Title}' featured status updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var service = await db.ServiceItems.FindAsync(id);
        if (service is null) return NotFound();

        var worksUsingService = await db.PortfolioWorks.AnyAsync(w => w.ServiceItemId == id);
        if (worksUsingService)
        {
            TempData["Error"] = $"Cannot delete '{service.Title}' because it is linked to portfolio works.";
            return RedirectToAction(nameof(Index));
        }

        db.ServiceItems.Remove(service);
        await db.SaveChangesAsync();
        TempData["Success"] = $"Service '{service.Title}' deleted.";
        return RedirectToAction(nameof(Index));
    }

    private async Task LoadCategories()
    {
        ViewBag.Categories = await db.ServiceCategories.AsNoTracking().OrderBy(c => c.Name).ToListAsync();
    }

    private bool ValidateImage(IFormFile? imageFile)
    {
        if (imageFile is not { Length: > 0 }) return true;
        var extension = Path.GetExtension(imageFile.FileName);
        if (!AllowedImageExtensions.Contains(extension))
        {
            ModelState.AddModelError("imageFile", "Upload a JPG, PNG, or WEBP image.");
            return false;
        }
        if (imageFile.Length > MaxImageSize)
        {
            ModelState.AddModelError("imageFile", "Images must be 10 MB or smaller.");
            return false;
        }
        if (!UploadInspector.ContentsMatchExtension(imageFile))
        {
            ModelState.AddModelError("imageFile", "This file is not a real JPG, PNG or WEBP image.");
            return false;
        }
        return true;
    }

    private async Task<string> SaveImageAsync(IFormFile imageFile)
    {
        var extension = Path.GetExtension(imageFile.FileName).ToLowerInvariant();
        var folder = Path.Combine(env.WebRootPath, "uploads", "services");
        Directory.CreateDirectory(folder);
        var fileName = $"{Guid.NewGuid():N}{extension}";
        await using var stream = System.IO.File.Create(Path.Combine(folder, fileName));
        await imageFile.CopyToAsync(stream);
        return $"/uploads/services/{fileName}";
    }
}
