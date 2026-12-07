using System.Text.RegularExpressions;
using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using GrowSaleProducts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GrowSaleProducts.Areas.Admin.Controllers;

// Design Studio Management. New categories and templates are added here, without touching the source code.
[Area("Admin"), Authorize(Roles = AppRoles.Admin)]
public class DesignStudioController(
    ApplicationDbContext db,
    IWebHostEnvironment environment,
    NotificationService notifications,
    AuditService audit,
    IOptions<PrintCheckerOptions> options) : Controller
{
    private const long MaxImageSize = 10 * 1024 * 1024;
    private readonly PrintCheckerOptions settings = options.Value;

    public async Task<IActionResult> Index()
    {
        ViewBag.Categories = await db.DesignCategories.CountAsync();
        ViewBag.Templates = await db.DesignTemplates.CountAsync();
        ViewBag.ActiveTemplates = await db.DesignTemplates.CountAsync(x => x.IsActive);
        ViewBag.Drafts = await db.CustomerDesigns.CountAsync(x => x.Status == DesignStatuses.Draft);
        ViewBag.Submitted = await db.CustomerDesigns.CountAsync(x => x.Status != DesignStatuses.Draft);
        ViewBag.Analyses = await db.DesignAnalyses.CountAsync();
        ViewBag.AwaitingReview = await db.CustomerDesigns.AsNoTracking().Include(x => x.Category)
            .Where(x => x.Status == DesignStatuses.Submitted).OrderBy(x => x.UpdatedAt).Take(8).ToListAsync();
        return View();
    }

    // ---------- Categories ----------

    public async Task<IActionResult> Categories()
    {
        return View(await db.DesignCategories.AsNoTracking().Include(x => x.Templates).Include(x => x.ServiceCategory)
            .OrderBy(x => x.DisplayOrder).ThenBy(x => x.Name).ToListAsync());
    }

    [HttpGet]
    public async Task<IActionResult> CategoryCreate()
    {
        await LoadCategoryLists();
        return View("CategoryForm", new DesignCategory { DisplayOrder = await db.DesignCategories.CountAsync() + 1 });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CategoryCreate(DesignCategory form)
    {
        form.Slug = MakeSlug(form.Name);
        ModelState.Remove(nameof(form.Slug));
        await ValidateCategory(form, null);
        if (!ModelState.IsValid)
        {
            await LoadCategoryLists();
            return View("CategoryForm", form);
        }
        db.DesignCategories.Add(new DesignCategory
        {
            Name = form.Name.Trim(),
            Slug = form.Slug,
            Description = form.Description,
            Icon = form.Icon,
            DisplayOrder = form.DisplayOrder,
            IsActive = form.IsActive,
            MockupType = form.MockupType,
            PrintProfileKey = form.PrintProfileKey,
            HasBackSide = form.HasBackSide,
            ServiceCategoryId = form.ServiceCategoryId
        });
        await db.SaveChangesAsync();
        await audit.LogAsync("Created design category", nameof(DesignCategory), form.Slug, form.Name);
        TempData["Success"] = $"Category '{form.Name}' added.";
        return RedirectToAction(nameof(Categories));
    }

    [HttpGet]
    public async Task<IActionResult> CategoryEdit(int id)
    {
        var category = await db.DesignCategories.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (category is null) return NotFound();
        await LoadCategoryLists();
        return View("CategoryForm", category);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CategoryEdit(int id, DesignCategory form)
    {
        var category = await db.DesignCategories.FindAsync(id);
        if (category is null) return NotFound();
        form.Id = id;
        form.Slug = MakeSlug(form.Name);
        ModelState.Remove(nameof(form.Slug));
        await ValidateCategory(form, id);
        if (!ModelState.IsValid)
        {
            await LoadCategoryLists();
            return View("CategoryForm", form);
        }
        category.Name = form.Name.Trim();
        category.Slug = form.Slug;
        category.Description = form.Description;
        category.Icon = form.Icon;
        category.DisplayOrder = form.DisplayOrder;
        category.IsActive = form.IsActive;
        category.MockupType = form.MockupType;
        category.PrintProfileKey = form.PrintProfileKey;
        category.HasBackSide = form.HasBackSide;
        category.ServiceCategoryId = form.ServiceCategoryId;
        await db.SaveChangesAsync();
        TempData["Success"] = $"Category '{category.Name}' updated.";
        return RedirectToAction(nameof(Categories));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CategoryDelete(int id)
    {
        var category = await db.DesignCategories.FindAsync(id);
        if (category is null) return NotFound();
        var templates = await db.DesignTemplates.CountAsync(x => x.DesignCategoryId == id);
        var designs = await db.CustomerDesigns.CountAsync(x => x.CategoryId == id);
        if (templates + designs > 0)
        {
            TempData["Error"] = $"'{category.Name}' is used by {templates} template(s) and {designs} customer design(s), so it cannot be deleted. Deactivate it instead.";
            return RedirectToAction(nameof(Categories));
        }
        db.DesignCategories.Remove(category);
        await db.SaveChangesAsync();
        await audit.LogAsync("Deleted design category", nameof(DesignCategory), id, category.Name);
        TempData["Success"] = $"Category '{category.Name}' deleted.";
        return RedirectToAction(nameof(Categories));
    }

    // ---------- Templates ----------

    public async Task<IActionResult> Templates(int? category)
    {
        ViewBag.Categories = await db.DesignCategories.AsNoTracking().OrderBy(x => x.DisplayOrder).ToListAsync();
        ViewBag.Category = category;
        var query = db.DesignTemplates.AsNoTracking().Include(x => x.Category).Include(x => x.ServiceItem).AsQueryable();
        if (category.HasValue) query = query.Where(x => x.DesignCategoryId == category);
        return View(await query.OrderBy(x => x.Category!.DisplayOrder).ThenBy(x => x.Name).ToListAsync());
    }

    [HttpGet]
    public async Task<IActionResult> TemplateCreate()
    {
        await LoadTemplateLists();
        return View("TemplateForm", new DesignTemplate());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TemplateCreate(DesignTemplate form, IFormFile? previewImage)
    {
        await ValidateTemplate(form, previewImage);
        if (!ModelState.IsValid)
        {
            await LoadTemplateLists();
            return View("TemplateForm", form);
        }
        var template = new DesignTemplate();
        CopyTemplate(form, template);
        if (previewImage is { Length: > 0 }) template.PreviewImagePath = await SavePublicImage(previewImage);
        db.DesignTemplates.Add(template);
        await db.SaveChangesAsync();
        await audit.LogAsync("Created design template", nameof(DesignTemplate), template.Id, template.Name);
        TempData["Success"] = $"Template '{template.Name}' created. Now design it in the editor.";
        return RedirectToAction(nameof(TemplateEditor), new { id = template.Id });
    }

    [HttpGet]
    public async Task<IActionResult> TemplateEdit(int id)
    {
        var template = await db.DesignTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (template is null) return NotFound();
        await LoadTemplateLists();
        return View("TemplateForm", template);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TemplateEdit(int id, DesignTemplate form, IFormFile? previewImage)
    {
        var template = await db.DesignTemplates.FindAsync(id);
        if (template is null) return NotFound();
        form.Id = id;
        form.PreviewImagePath = template.PreviewImagePath;
        await ValidateTemplate(form, previewImage);
        if (!ModelState.IsValid)
        {
            await LoadTemplateLists();
            return View("TemplateForm", form);
        }
        CopyTemplate(form, template);
        if (previewImage is { Length: > 0 })
        {
            DeletePublicImage(template.PreviewImagePath);
            template.PreviewImagePath = await SavePublicImage(previewImage);
        }
        template.UpdatedAt = DateTime.Now;
        await db.SaveChangesAsync();
        TempData["Success"] = $"Template '{template.Name}' updated.";
        return RedirectToAction(nameof(Templates));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TemplateToggle(int id)
    {
        var template = await db.DesignTemplates.FindAsync(id);
        if (template is null) return NotFound();
        if (!template.IsActive && string.IsNullOrEmpty(template.DesignJson))
        {
            TempData["Error"] = "Design this template in the editor before activating it.";
            return RedirectToAction(nameof(Templates));
        }
        template.IsActive = !template.IsActive;
        await db.SaveChangesAsync();
        TempData["Success"] = $"Template '{template.Name}' is now {(template.IsActive ? "active" : "inactive")}.";
        return RedirectToAction(nameof(Templates));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TemplateDelete(int id)
    {
        var template = await db.DesignTemplates.FindAsync(id);
        if (template is null) return NotFound();
        if (await db.CustomerDesigns.AnyAsync(x => x.TemplateId == id))
        {
            TempData["Error"] = $"Customers have designs based on '{template.Name}', so it cannot be deleted. Deactivate it instead.";
            return RedirectToAction(nameof(Templates));
        }
        db.DesignTemplates.Remove(template);
        await db.SaveChangesAsync();
        DeletePublicImage(template.PreviewImagePath);
        await audit.LogAsync("Deleted design template", nameof(DesignTemplate), id, template.Name);
        TempData["Success"] = $"Template '{template.Name}' deleted.";
        return RedirectToAction(nameof(Templates));
    }

    [HttpGet]
    public async Task<IActionResult> TemplateEditor(int id)
    {
        var template = await db.DesignTemplates.AsNoTracking().Include(x => x.Category).FirstOrDefaultAsync(x => x.Id == id);
        if (template?.Category is null) return NotFound();
        return View("~/Views/DesignStudio/Editor.cshtml", new DesignEditorModel
        {
            Mode = "template",
            DesignId = template.Id,
            DesignName = template.Name,
            DesignJson = template.DesignJson,
            Width = template.CanvasWidth,
            Height = template.CanvasHeight,
            Unit = template.Unit,
            HasBack = template.Category.HasBackSide,
            Mockup = template.Category.MockupType,
            CategoryName = template.Category.Name,
            ProfileName = settings.Find(template.Category.PrintProfileKey)?.Name,
            SaveUrl = Url.Action(nameof(TemplateSaveDesign))!,
            UploadUrl = Url.Action(nameof(TemplateUploadImage))!,
            BackUrl = Url.Action(nameof(Templates))!
        });
    }

    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(24 * 1024 * 1024)]
    public async Task<IActionResult> TemplateSaveDesign(int id, string? designName, string? designJson, IFormFile? preview)
    {
        var template = await db.DesignTemplates.FindAsync(id);
        if (template is null) return NotFound();
        var name = (designName ?? "").Trim();
        if (name.Length is 0 or > 120) return BadRequest(new { error = "Give the template a name of up to 120 characters." });
        var jsonError = DesignStudioService.ValidateDesignJson(designJson);
        if (jsonError is not null) return BadRequest(new { error = jsonError });

        if (preview is not null)
        {
            var (format, error) = await UploadInspector.InspectAsync(preview, [UploadInspector.Png], DesignStudioService.MaxPreviewBytes);
            if (format is null) return BadRequest(new { error });
            DeletePublicImage(template.PreviewImagePath);
            template.PreviewImagePath = await SavePublicImage(preview);
        }
        template.Name = name;
        template.DesignJson = designJson;
        template.UpdatedAt = DateTime.Now;
        await db.SaveChangesAsync();
        return Json(new { id = template.Id });
    }

    // A template's images must load for every customer, so they are public files rather than private uploads.
    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(12 * 1024 * 1024)]
    public async Task<IActionResult> TemplateUploadImage(IFormFile? file)
    {
        var (format, error) = await UploadInspector.InspectAsync(file, UploadInspector.ImageFormats, MaxImageSize);
        return format is null ? BadRequest(new { error }) : Json(new { url = await SavePublicImage(file!), name = file!.FileName });
    }

    // ---------- Customer designs ----------

    public async Task<IActionResult> Designs(string? status, string? search, int page = 1)
    {
        const int pageSize = 18;
        var query = db.CustomerDesigns.AsNoTracking().Include(x => x.Category).Include(x => x.Customer).AsQueryable();
        if (status == "Submitted designs") query = query.Where(x => x.Status != DesignStatuses.Draft);
        else if (DesignStatuses.All.Contains(status)) query = query.Where(x => x.Status == status);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(x => x.DesignName.ToLower().Contains(term) || x.Customer!.Email!.ToLower().Contains(term));
        }
        var total = await query.CountAsync();
        ViewBag.TotalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
        page = Math.Clamp(page, 1, (int)ViewBag.TotalPages);
        ViewBag.Page = page;
        ViewBag.Status = status;
        ViewBag.Search = search;
        return View(await query.OrderByDescending(x => x.UpdatedAt).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync());
    }

    public async Task<IActionResult> DesignDetails(int id)
    {
        var design = await db.CustomerDesigns.AsNoTracking().Include(x => x.Category).Include(x => x.Customer).Include(x => x.Template)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (design is null) return NotFound();
        ViewBag.Enquiry = await db.Enquiries.AsNoTracking().FirstOrDefaultAsync(x => x.CustomerDesignId == id);
        ViewBag.Analyses = await db.DesignAnalyses.AsNoTracking().Where(x => x.CustomerDesignId == id).OrderByDescending(x => x.Id).ToListAsync();
        return View(design);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DesignReview(int id, string decision, string? note)
    {
        var design = await db.CustomerDesigns.FindAsync(id);
        if (design is null) return NotFound();
        if (design.Status == DesignStatuses.Draft)
        {
            TempData["Error"] = "A draft has not been submitted yet, so it cannot be reviewed.";
            return RedirectToAction(nameof(DesignDetails), new { id });
        }

        var status = decision switch
        {
            "review" => DesignStatuses.UnderReview,
            "approve" => DesignStatuses.Approved,
            "reject" => DesignStatuses.Rejected,
            _ => null
        };
        if (status is null) return BadRequest();
        if (status == DesignStatuses.Rejected && string.IsNullOrWhiteSpace(note))
        {
            TempData["Error"] = "Please tell the customer why this design was rejected.";
            return RedirectToAction(nameof(DesignDetails), new { id });
        }

        design.Status = status;
        design.ReviewNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        design.UpdatedAt = DateTime.Now;
        await db.SaveChangesAsync();
        await audit.LogAsync("Reviewed customer design", nameof(CustomerDesign), id, status);
        await notifications.NotifyAsync(design.CustomerUserId, "Design update", $"Your design \"{design.DesignName}\" is now: {status}.", "/Customer/Designs");
        TempData["Success"] = $"Design marked as {status}.";
        return RedirectToAction(nameof(DesignDetails), new { id });
    }

    // ---------- Checker results ----------

    public async Task<IActionResult> Analyses(string? status, int page = 1)
    {
        const int pageSize = 20;
        var query = db.DesignAnalyses.AsNoTracking().Include(x => x.Owner).AsQueryable();
        if (status is AnalysisStatuses.PrintReady or AnalysisStatuses.NeedsAttention or AnalysisStatuses.NotRecommended)
            query = query.Where(x => x.AnalysisStatus == status);
        var total = await query.CountAsync();
        ViewBag.TotalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
        page = Math.Clamp(page, 1, (int)ViewBag.TotalPages);
        ViewBag.Page = page;
        ViewBag.Status = status;
        return View(await query.OrderByDescending(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync());
    }

    public async Task<IActionResult> AnalysisDetails(int id)
    {
        var analysis = await db.DesignAnalyses.AsNoTracking().Include(x => x.Owner).Include(x => x.ServiceCategory).Include(x => x.ServiceItem)
            .FirstOrDefaultAsync(x => x.Id == id);
        return analysis is null ? NotFound() : View(analysis);
    }

    // ---------- Shared ----------

    private async Task ValidateCategory(DesignCategory form, int? id)
    {
        if (await db.DesignCategories.AnyAsync(x => x.Slug == form.Slug && x.Id != id))
            ModelState.AddModelError(nameof(form.Name), "A category with this name already exists.");
        if (!MockupTypes.All.Contains(form.MockupType))
            ModelState.AddModelError(nameof(form.MockupType), "Choose a product mockup.");
        if (settings.Find(form.PrintProfileKey) is null)
            ModelState.AddModelError(nameof(form.PrintProfileKey), "Choose a print profile.");
        if (form.ServiceCategoryId.HasValue && !await db.ServiceCategories.AnyAsync(x => x.Id == form.ServiceCategoryId))
            ModelState.AddModelError(nameof(form.ServiceCategoryId), "Choose a valid printing category.");
        if (!Regex.IsMatch(form.Icon ?? "", "^bi-[a-z0-9-]+$"))
            ModelState.AddModelError(nameof(form.Icon), "Use a Bootstrap icon name, for example bi-palette.");
    }

    private async Task ValidateTemplate(DesignTemplate form, IFormFile? previewImage)
    {
        if (!await db.DesignCategories.AnyAsync(x => x.Id == form.DesignCategoryId))
            ModelState.AddModelError(nameof(form.DesignCategoryId), "Choose a design category.");
        if (form.ServiceItemId.HasValue && !await db.ServiceItems.AnyAsync(x => x.Id == form.ServiceItemId))
            ModelState.AddModelError(nameof(form.ServiceItemId), "Choose a valid printing service.");
        if (!DesignUnits.All.Contains(form.Unit))
            ModelState.AddModelError(nameof(form.Unit), "Choose mm, cm or inches.");
        if (previewImage is { Length: > 0 })
        {
            var (format, error) = await UploadInspector.InspectAsync(previewImage, UploadInspector.ImageFormats, MaxImageSize);
            if (format is null) ModelState.AddModelError("previewImage", error ?? "Upload a JPG, PNG or WEBP image.");
        }
    }

    private static void CopyTemplate(DesignTemplate form, DesignTemplate template)
    {
        template.Name = form.Name.Trim();
        template.Description = form.Description;
        template.DesignCategoryId = form.DesignCategoryId;
        template.ServiceItemId = form.ServiceItemId;
        template.CanvasWidth = form.CanvasWidth;
        template.CanvasHeight = form.CanvasHeight;
        template.Unit = form.Unit;
        template.CustomizationOptions = form.CustomizationOptions;
        template.IsActive = form.IsActive;
    }

    private async Task<string> SavePublicImage(IFormFile file)
    {
        var extension = UploadInspector.ExtensionFor(UploadInspector.FormatForExtension(file.FileName) ?? UploadInspector.Png);
        var folder = Directory.CreateDirectory(Path.Combine(environment.WebRootPath, "uploads", "templates")).FullName;
        var fileName = $"{Guid.NewGuid():N}{extension}";
        await using var stream = System.IO.File.Create(Path.Combine(folder, fileName));
        await file.CopyToAsync(stream);
        return $"/uploads/templates/{fileName}";
    }

    // Only files this page uploaded are removed. Seeded previews live under /images and are left alone.
    private void DeletePublicImage(string? publicPath)
    {
        if (publicPath is null || !publicPath.StartsWith("/uploads/templates/", StringComparison.Ordinal)) return;
        var path = Path.Combine(environment.WebRootPath, "uploads", "templates", Path.GetFileName(publicPath));
        try
        {
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
        }
        catch (IOException)
        {
            // A locked old preview should not fail the save.
        }
    }

    private async Task LoadCategoryLists()
    {
        ViewBag.ServiceCategories = await db.ServiceCategories.AsNoTracking().OrderBy(x => x.Name).ToListAsync();
        ViewBag.Profiles = settings.Profiles;
    }

    private async Task LoadTemplateLists()
    {
        ViewBag.Categories = await db.DesignCategories.AsNoTracking().OrderBy(x => x.DisplayOrder).ToListAsync();
        ViewBag.Services = await db.ServiceItems.AsNoTracking().OrderBy(x => x.Title).ToListAsync();
    }

    private static string MakeSlug(string? text) =>
        string.Join("-", new string((text ?? "").ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
