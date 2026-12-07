using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using GrowSaleProducts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = AppRoles.AllStaff)]
public class WorksController(ApplicationDbContext db, IWebHostEnvironment env) : Controller
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".svg"
    };
    private const long MaxImageSize = 10 * 1024 * 1024;

    public async Task<IActionResult> Index()
    {
        var works = await db.PortfolioWorks
            .AsNoTracking()
            .Include(w => w.ServiceItem)
            .OrderByDescending(w => w.Id)
            .ToListAsync();
        return View(works);
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        await LoadServices();
        return View(new PortfolioWork { ImagePath = "/images/works/tshirt-print.svg" });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(PortfolioWork work, IFormFile? imageFile)
    {
        if (!await db.ServiceItems.AnyAsync(service => service.Id == work.ServiceItemId))
            ModelState.AddModelError(nameof(work.ServiceItemId), "Choose a valid service.");

        if (imageFile is not null && imageFile.Length > 0)
        {
            var ext = Path.GetExtension(imageFile.FileName);
            if (!AllowedExtensions.Contains(ext))
            {
                ModelState.AddModelError("", "Please upload a valid image file (JPG, PNG, WEBP, or SVG).");
            }
            else if (imageFile.Length > MaxImageSize)
            {
                ModelState.AddModelError("", "Project images must be 10 MB or smaller.");
            }
            else if (!ext.Equals(".svg", StringComparison.OrdinalIgnoreCase) && !UploadInspector.ContentsMatchExtension(imageFile))
            {
                ModelState.AddModelError("", "This file is not a real JPG, PNG or WEBP image.");
            }
        }

        if (string.IsNullOrWhiteSpace(work.ImagePath))
        {
            work.ImagePath = "/images/placeholder-print.svg";
        }

        if (!ModelState.IsValid)
        {
            await LoadServices();
            return View(work);
        }

        if (imageFile is not null && imageFile.Length > 0)
            work.ImagePath = await SaveImageAsync(imageFile);

        db.PortfolioWorks.Add(work);
        await db.SaveChangesAsync();
        TempData["Success"] = $"Portfolio work '{work.ProjectTitle}' added successfully.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var work = await db.PortfolioWorks.FindAsync(id);
        if (work is null) return NotFound();
        await LoadServices();
        return View(work);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, PortfolioWork form, IFormFile? imageFile)
    {
        if (id != form.Id) return BadRequest();
        var work = await db.PortfolioWorks.FindAsync(id);
        if (work is null) return NotFound();
        if (!await db.ServiceItems.AnyAsync(service => service.Id == form.ServiceItemId))
            ModelState.AddModelError(nameof(form.ServiceItemId), "Choose a valid service.");

        if (imageFile is not null && imageFile.Length > 0)
        {
            var ext = Path.GetExtension(imageFile.FileName);
            if (!AllowedExtensions.Contains(ext))
            {
                ModelState.AddModelError("", "Please upload a valid image file (JPG, PNG, WEBP, or SVG).");
            }
            else if (imageFile.Length > MaxImageSize)
            {
                ModelState.AddModelError("", "Project images must be 10 MB or smaller.");
            }
            else if (!ext.Equals(".svg", StringComparison.OrdinalIgnoreCase) && !UploadInspector.ContentsMatchExtension(imageFile))
            {
                ModelState.AddModelError("", "This file is not a real JPG, PNG or WEBP image.");
            }
        }

        if (!ModelState.IsValid)
        {
            await LoadServices();
            return View(form);
        }

        if (imageFile is not null && imageFile.Length > 0)
            work.ImagePath = await SaveImageAsync(imageFile);

        work.ProjectTitle = form.ProjectTitle;
        work.ServiceItemId = form.ServiceItemId;
        work.ClientIndustry = form.ClientIndustry;
        work.MaterialType = form.MaterialType;
        work.CompletionDate = form.CompletionDate;
        if (!string.IsNullOrWhiteSpace(form.ImagePath) && (imageFile is null || imageFile.Length == 0))
        {
            work.ImagePath = form.ImagePath;
        }

        await db.SaveChangesAsync();
        TempData["Success"] = $"Portfolio work '{work.ProjectTitle}' updated successfully.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var work = await db.PortfolioWorks.FindAsync(id);
        if (work is null) return NotFound();
        db.PortfolioWorks.Remove(work);
        await db.SaveChangesAsync();
        TempData["Success"] = $"Portfolio work '{work.ProjectTitle}' deleted.";
        return RedirectToAction(nameof(Index));
    }

    private async Task LoadServices()
    {
        ViewBag.Services = await db.ServiceItems.AsNoTracking().OrderBy(s => s.Title).ToListAsync();
    }

    private async Task<string> SaveImageAsync(IFormFile imageFile)
    {
        var ext = Path.GetExtension(imageFile.FileName).ToLowerInvariant();
        var folder = Path.Combine(env.WebRootPath, "uploads", "works");
        Directory.CreateDirectory(folder);
        var filename = $"{Guid.NewGuid():N}{ext}";
        var fullPath = Path.Combine(folder, filename);
        await using var stream = System.IO.File.Create(fullPath);
        await imageFile.CopyToAsync(stream);
        return $"/uploads/works/{filename}";
    }
}
