using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using GrowSaleProducts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GrowSaleProducts.Controllers;

// Visitors can browse the options and templates. Everything that creates or reads a design needs a login.
public class DesignStudioController(
    ApplicationDbContext db,
    DesignStudioService studio,
    DesignAnalysisService analyses,
    DesignFileStore files,
    IOptions<PrintCheckerOptions> options) : Controller
{
    private readonly PrintCheckerOptions settings = options.Value;

    public async Task<IActionResult> Index()
    {
        ViewBag.Categories = await ActiveCategories().ToListAsync();
        return View();
    }

    public async Task<IActionResult> Templates(int? category, string? search)
    {
        var query = db.DesignTemplates.AsNoTracking().Include(x => x.Category)
            .Where(x => x.IsActive && x.DesignJson != null && x.Category!.IsActive);
        var browsing = !category.HasValue && string.IsNullOrWhiteSpace(search);

        if (browsing)
        {
            ViewBag.Popular = await query.Where(x => x.UseCount > 0).OrderByDescending(x => x.UseCount).ThenByDescending(x => x.Id).Take(4).ToListAsync();
            ViewBag.Recent = await query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Take(4).ToListAsync();
        }
        if (category.HasValue) query = query.Where(x => x.DesignCategoryId == category);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(x => x.Name.ToLower().Contains(term)
                || (x.Description != null && x.Description.ToLower().Contains(term))
                || x.Category!.Name.ToLower().Contains(term));
        }

        ViewBag.Categories = await ActiveCategories().ToListAsync();
        ViewBag.Category = category;
        ViewBag.Search = search;
        ViewBag.Browsing = browsing;
        return View(await query.OrderBy(x => x.Category!.DisplayOrder).ThenBy(x => x.Name).ToListAsync());
    }

    [HttpGet, Authorize(Roles = AppRoles.Customer)]
    public async Task<IActionResult> New(int? category)
    {
        await LoadNewDesignLists();
        return View(new NewDesignForm { CategoryId = category });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = AppRoles.Customer)]
    public async Task<IActionResult> New(NewDesignForm form)
    {
        if (!DesignUnits.All.Contains(form.Unit)) ModelState.AddModelError(nameof(form.Unit), "Choose mm, cm or inches.");
        if (form.Orientation is not ("Portrait" or "Landscape")) ModelState.AddModelError(nameof(form.Orientation), "Choose portrait or landscape.");
        if (form.CanvasWidth is null) ModelState.AddModelError(nameof(form.CanvasWidth), "Enter the canvas width.");
        if (form.CanvasHeight is null) ModelState.AddModelError(nameof(form.CanvasHeight), "Enter the canvas height.");
        if (form.CategoryId.HasValue && !await db.DesignCategories.AnyAsync(x => x.Id == form.CategoryId && x.IsActive))
            ModelState.AddModelError(nameof(form.CategoryId), "Choose a valid printing category.");
        if (!ModelState.IsValid)
        {
            await LoadNewDesignLists();
            return View(form);
        }

        // The orientation decides which side is the long one, whichever way round the numbers were typed.
        var longSide = Math.Max(form.CanvasWidth!.Value, form.CanvasHeight!.Value);
        var shortSide = Math.Min(form.CanvasWidth.Value, form.CanvasHeight.Value);
        var design = new CustomerDesign
        {
            CustomerUserId = User.UserId(),
            DesignName = form.DesignName.Trim(),
            CategoryId = form.CategoryId,
            ProductType = form.ProductType.Trim(),
            CanvasWidth = form.Orientation == "Landscape" ? longSide : shortSide,
            CanvasHeight = form.Orientation == "Landscape" ? shortSide : longSide,
            Unit = form.Unit,
            Orientation = form.Orientation
        };
        db.CustomerDesigns.Add(design);
        await db.SaveChangesAsync();
        return RedirectToAction(nameof(Editor), new { id = design.Id });
    }

    // Opens a template in the editor. Nothing is stored until the customer saves.
    [HttpGet, Authorize(Roles = AppRoles.Customer)]
    public async Task<IActionResult> Customize(int id)
    {
        var template = await db.DesignTemplates.AsNoTracking().Include(x => x.Category)
            .FirstOrDefaultAsync(x => x.Id == id && x.IsActive && x.DesignJson != null);
        if (template?.Category is null) return NotFound();

        return View("Editor", new DesignEditorModel
        {
            Mode = "customer",
            DesignId = 0,
            TemplateId = template.Id,
            DesignName = template.Name,
            DesignJson = template.DesignJson,
            Width = template.CanvasWidth,
            Height = template.CanvasHeight,
            Unit = template.Unit,
            HasBack = template.Category.HasBackSide,
            Mockup = template.Category.MockupType,
            CategoryName = template.Category.Name,
            ProfileName = settings.Find(template.Category.PrintProfileKey)?.Name,
            SaveUrl = Url.Action(nameof(Save))!,
            UploadUrl = Url.Action(nameof(UploadAsset))!,
            AssetsUrl = Url.Action(nameof(Assets)),
            PrintFilesUrl = Url.Action(nameof(PreparePrint)),
            BackUrl = Url.Action(nameof(Templates))!
        });
    }

    [HttpGet, Authorize(Roles = AppRoles.Customer)]
    public async Task<IActionResult> Editor(int id)
    {
        var design = await MyDesigns().Include(x => x.Category).FirstOrDefaultAsync(x => x.Id == id);
        if (design is null) return NotFound();
        if (!design.IsEditable)
        {
            TempData["Error"] = "This design has been submitted and can no longer be changed. Create a new revision to make changes.";
            return RedirectToAction("Index", "Designs", new { area = "Customer" });
        }

        return View(new DesignEditorModel
        {
            Mode = "customer",
            DesignId = design.Id,
            TemplateId = design.TemplateId,
            DesignName = design.DesignName,
            DesignJson = design.DesignJson,
            Width = design.CanvasWidth,
            Height = design.CanvasHeight,
            Unit = design.Unit,
            HasBack = design.Category?.HasBackSide ?? false,
            Mockup = design.Category?.MockupType ?? MockupTypes.Flat,
            CategoryName = design.Category?.Name,
            ProfileName = settings.Find(design.Category?.PrintProfileKey)?.Name,
            SaveUrl = Url.Action(nameof(Save))!,
            UploadUrl = Url.Action(nameof(UploadAsset))!,
            AssetsUrl = Url.Action(nameof(Assets)),
            PrintFilesUrl = Url.Action(nameof(PreparePrint)),
            BackUrl = Url.Action("Index", "Designs", new { area = "Customer" })!
        });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = AppRoles.Customer), RequestSizeLimit(24 * 1024 * 1024)]
    public async Task<IActionResult> Save(int id, int? templateId, string? designName, string? designJson, IFormFile? preview, IFormFile? backPreview)
    {
        var name = (designName ?? "").Trim();
        if (name.Length is 0 or > 120) return BadRequest(new { error = "Give your design a name of up to 120 characters." });
        var jsonError = DesignStudioService.ValidateDesignJson(designJson);
        if (jsonError is not null) return BadRequest(new { error = jsonError });

        CustomerDesign? design;
        if (id == 0)
        {
            // The first save of a customized template. Its size and category come from the template, not the page.
            var template = await db.DesignTemplates.FirstOrDefaultAsync(x => x.Id == templateId && x.IsActive);
            if (template is null) return BadRequest(new { error = "This template is no longer available." });
            design = new CustomerDesign
            {
                CustomerUserId = User.UserId(),
                TemplateId = template.Id,
                CategoryId = template.DesignCategoryId,
                ProductType = template.Name,
                CanvasWidth = template.CanvasWidth,
                CanvasHeight = template.CanvasHeight,
                Unit = template.Unit,
                Orientation = template.CanvasWidth >= template.CanvasHeight ? "Landscape" : "Portrait"
            };
            db.CustomerDesigns.Add(design);
            template.UseCount++;
        }
        else
        {
            design = await db.CustomerDesigns.FirstOrDefaultAsync(x => x.Id == id && x.CustomerUserId == User.UserId());
            if (design is null) return NotFound();
            if (!design.IsEditable) return Conflict(new { error = "This design has been submitted and can no longer be changed. Create a new revision from My Designs." });
        }

        if (preview is not null)
        {
            var (fileName, error) = await studio.SaveRenderedImageAsync(preview, DesignFileStore.Previews, DesignStudioService.MaxPreviewBytes);
            if (fileName is null) return BadRequest(new { error });
            files.Delete(DesignFileStore.Previews, design.PreviewImagePath);
            design.PreviewImagePath = fileName;
        }
        if (backPreview is not null)
        {
            var (fileName, error) = await studio.SaveRenderedImageAsync(backPreview, DesignFileStore.Previews, DesignStudioService.MaxPreviewBytes);
            if (fileName is null) return BadRequest(new { error });
            files.Delete(DesignFileStore.Previews, design.BackPreviewImagePath);
            design.BackPreviewImagePath = fileName;
        }

        // A print file made before this save no longer matches the design.
        files.Delete(DesignFileStore.PrintFiles, design.PrintFilePath);
        files.Delete(DesignFileStore.PrintFiles, design.BackPrintFilePath);
        design.PrintFilePath = null;
        design.BackPrintFilePath = null;

        design.DesignName = name;
        design.DesignJson = designJson;
        design.UpdatedAt = DateTime.Now;
        await db.SaveChangesAsync();
        return Json(new { id = design.Id, editorUrl = Url.Action(nameof(Editor), new { id = design.Id }) });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = AppRoles.Customer), RequestSizeLimit(12 * 1024 * 1024)]
    public async Task<IActionResult> UploadAsset(IFormFile? file)
    {
        var (format, error) = await UploadInspector.InspectAsync(file, UploadInspector.ImageFormats, DesignStudioService.MaxAssetBytes);
        if (format is null) return BadRequest(new { error });

        var fileName = await files.SaveAsync(DesignFileStore.Assets, file!, UploadInspector.ExtensionFor(format));
        var size = DesignStudioService.ReadImageSize(files.PathOf(DesignFileStore.Assets, fileName)!);
        if (size is null)
        {
            files.Delete(DesignFileStore.Assets, fileName);
            return BadRequest(new { error = "This image could not be read. It may be damaged, so please save it again." });
        }

        var asset = new DesignAsset
        {
            CustomerUserId = User.UserId(),
            FileName = fileName,
            OriginalName = Path.GetFileName(file!.FileName),
            ContentType = UploadInspector.ContentTypeFor(format),
            FileSize = file.Length,
            Width = size.Value.Width,
            Height = size.Value.Height
        };
        db.DesignAssets.Add(asset);
        await db.SaveChangesAsync();
        return Json(new { id = asset.Id, url = Url.Action(nameof(Asset), new { id = asset.Id }), name = asset.OriginalName });
    }

    [HttpGet, Authorize(Roles = AppRoles.Customer)]
    public async Task<IActionResult> Assets()
    {
        var userId = User.UserId();
        var assets = await db.DesignAssets.AsNoTracking().Where(x => x.CustomerUserId == userId).OrderByDescending(x => x.Id).Take(24)
            .Select(x => new { x.Id, Name = x.OriginalName }).ToListAsync();
        return Json(assets.Select(x => new { x.Id, x.Name, url = Url.Action(nameof(Asset), new { id = x.Id }) }));
    }

    [HttpGet, Authorize]
    public async Task<IActionResult> Asset(int id)
    {
        var asset = await db.DesignAssets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (asset is null) return NotFound();
        if (asset.CustomerUserId != User.UserId() && !User.IsInRole(AppRoles.Admin)) return NotFound();
        var path = files.PathOf(DesignFileStore.Assets, asset.FileName);
        if (path is null) return NotFound();
        Response.Headers.XContentTypeOptions = "nosniff";
        return PhysicalFile(path, asset.ContentType);
    }

    [HttpGet, Authorize]
    public async Task<IActionResult> Preview(int id, string? side, bool download = false)
    {
        var design = await db.CustomerDesigns.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (design is null || !await studio.CanViewAsync(User, design)) return NotFound();
        var path = files.PathOf(DesignFileStore.Previews, side == "back" ? design.BackPreviewImagePath : design.PreviewImagePath);
        if (path is null) return NotFound();
        Response.Headers.XContentTypeOptions = "nosniff";
        return download ? PhysicalFile(path, "image/png", $"{SafeDownloadName(design.DesignName)}-preview.png") : PhysicalFile(path, "image/png");
    }

    [HttpGet, Authorize]
    public async Task<IActionResult> PrintFile(int id, string? side)
    {
        var design = await db.CustomerDesigns.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (design is null || !await studio.CanViewAsync(User, design)) return NotFound();
        var path = files.PathOf(DesignFileStore.PrintFiles, side == "back" ? design.BackPrintFilePath : design.PrintFilePath);
        if (path is null) return NotFound();
        return PhysicalFile(path, "image/png", $"{SafeDownloadName(design.DesignName)}-{(side == "back" ? "back" : "front")}-print.png");
    }

    // Stores the print-resolution render the browser made, then either checks it or moves on to the printing request.
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = AppRoles.Customer), RequestSizeLimit(84 * 1024 * 1024)]
    public async Task<IActionResult> PreparePrint(int id, string? next, IFormFile? printFile, IFormFile? backPrintFile)
    {
        var design = await db.CustomerDesigns.Include(x => x.Category).FirstOrDefaultAsync(x => x.Id == id && x.CustomerUserId == User.UserId());
        if (design is null) return NotFound();
        if (!design.IsEditable) return Conflict(new { error = "This design has been submitted and can no longer be changed." });

        var (front, error) = await studio.SaveRenderedImageAsync(printFile, DesignFileStore.PrintFiles, DesignStudioService.MaxPrintBytes);
        if (front is null) return BadRequest(new { error });
        files.Delete(DesignFileStore.PrintFiles, design.PrintFilePath);
        design.PrintFilePath = front;

        if (backPrintFile is not null)
        {
            var (back, backError) = await studio.SaveRenderedImageAsync(backPrintFile, DesignFileStore.PrintFiles, DesignStudioService.MaxPrintBytes);
            if (back is null) return BadRequest(new { error = backError });
            files.Delete(DesignFileStore.PrintFiles, design.BackPrintFilePath);
            design.BackPrintFilePath = back;
        }
        await db.SaveChangesAsync();

        if (next != "check")
            return Json(new { url = Url.Action("Create", "Enquiry", new { designId = design.Id }) });

        var analysis = await AnalyzeDesignAsync(design);
        return analysis.Analysis is null
            ? BadRequest(new { error = analysis.Error })
            : Json(new { url = Url.Action("Result", "DesignChecker", new { id = analysis.Analysis.Id }) });
    }

    private async Task<(DesignAnalysis? Analysis, string? Error)> AnalyzeDesignAsync(CustomerDesign design)
    {
        var profile = settings.Find(design.Category?.PrintProfileKey) ?? analyses.DefaultProfile();
        var copy = await files.CopyAsync(DesignFileStore.PrintFiles, design.PrintFilePath, DesignFileStore.Analyses);
        if (copy is null) return (null, "The design could not be prepared for checking. Please try again.");

        var widthInches = DesignUnits.ToInches((double)design.CanvasWidth, design.Unit);
        var heightInches = DesignUnits.ToInches((double)design.CanvasHeight, design.Unit);
        var images = PrintDesignAnalyzer.InspectDesignJson(design.DesignJson, DesignStudioService.LogicalPerInch(widthInches, heightInches));
        var size = new FileInfo(files.PathOf(DesignFileStore.Analyses, copy)!).Length;
        return await analyses.RunAsync(new DesignAnalysisService.Job(
            design.CustomerUserId, $"{SafeDownloadName(design.DesignName)}.png", UploadInspector.Png, size, copy, profile,
            design.CanvasWidth, design.CanvasHeight, design.Unit, design.Category?.ServiceCategoryId, null, null, null, design.Id, images));
    }

    private IQueryable<CustomerDesign> MyDesigns()
    {
        var userId = User.UserId();
        return db.CustomerDesigns.Where(x => x.CustomerUserId == userId);
    }

    private IQueryable<DesignCategory> ActiveCategories() =>
        db.DesignCategories.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.DisplayOrder).ThenBy(x => x.Name);

    private async Task LoadNewDesignLists()
    {
        ViewBag.Categories = await ActiveCategories().ToListAsync();
        ViewBag.Presets = CanvasPresets.All;
    }

    private static string SafeDownloadName(string name)
    {
        var safe = new string(name.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_' or ' ').ToArray()).Trim().Replace(' ', '-');
        return safe.Length == 0 ? "design" : safe;
    }
}
