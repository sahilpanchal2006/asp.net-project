using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using GrowSaleProducts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GrowSaleProducts.Controllers;

// Login is required, like the enquiry form, because every check is saved against an account.
[Authorize]
public class DesignCheckerController(
    ApplicationDbContext db,
    DesignAnalysisService analyses,
    DesignStudioService studio,
    DesignFileStore files,
    IConfiguration config,
    IOptions<PrintCheckerOptions> options) : Controller
{
    private readonly PrintCheckerOptions settings = options.Value;

    [HttpGet]
    public async Task<IActionResult> Index(int? service)
    {
        var form = new DesignCheckForm { ServiceItemId = service };
        if (service.HasValue)
        {
            var chosen = await db.ServiceItems.AsNoTracking().Include(x => x.Category).FirstOrDefaultAsync(x => x.Id == service);
            if (chosen is not null)
            {
                form.ServiceCategoryId = chosen.CategoryId;
                form.PrintProfileKey = settings.Profiles.FirstOrDefault(x => x.ServiceCategories.Contains(chosen.Category?.Name ?? ""))?.Key ?? "";
            }
        }
        await LoadLists();
        return View(form);
    }

    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(32 * 1024 * 1024)]
    public async Task<IActionResult> Analyze(IFormFile? designFile, DesignCheckForm form)
    {
        var maxBytes = settings.MaxUploadMb * 1024L * 1024L;
        var (format, fileError) = await UploadInspector.InspectAsync(designFile, UploadInspector.AllFormats, maxBytes);
        if (format is null) ModelState.AddModelError("designFile", fileError ?? "Please choose a file.");

        await ValidateJob(form);
        var profile = settings.Find(form.PrintProfileKey);
        if (!ModelState.IsValid || format is null || profile is null)
        {
            await LoadLists();
            return View(nameof(Index), form);
        }

        var storedName = await files.SaveAsync(DesignFileStore.Analyses, designFile!, UploadInspector.ExtensionFor(format));
        var (analysis, error) = await analyses.RunAsync(new DesignAnalysisService.Job(
            User.UserId(), designFile!.FileName, format, designFile.Length, storedName, profile,
            form.PrintWidth!.Value, form.PrintHeight!.Value, form.Unit, form.ServiceCategoryId, form.ServiceItemId, form.Material?.Trim(), form.Quantity, null, null));
        if (analysis is null)
        {
            ModelState.AddModelError("designFile", error ?? "This file could not be analysed.");
            await LoadLists();
            return View(nameof(Index), form);
        }
        return RedirectToAction(nameof(Result), new { id = analysis.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Result(int id)
    {
        var analysis = await LoadAnalysis(id);
        if (analysis is null) return NotFound();
        if (!await studio.CanViewAsync(User, analysis)) return NotFound();
        return View(analysis);
    }

    [HttpGet]
    public async Task<IActionResult> Report(int id)
    {
        var analysis = await LoadAnalysis(id);
        if (analysis is null) return NotFound();
        if (!await studio.CanViewAsync(User, analysis)) return NotFound();

        var contact = $"{config["Business:DisplayPhone"]} | {config["Business:Email"]}";
        var bytes = AnalysisReportPdf.Build(analysis, config["Business:Name"] ?? "Grow Sale Products", contact);
        return File(bytes, "application/pdf", $"print-design-analysis-{analysis.Id}.pdf");
    }

    // The original upload. It lives outside wwwroot, so this is the only way to reach it.
    [HttpGet]
    public async Task<IActionResult> Design(int id)
    {
        var analysis = await db.DesignAnalyses.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (analysis is null) return NotFound();
        if (!await studio.CanViewAsync(User, analysis)) return NotFound();
        var path = files.PathOf(DesignFileStore.Analyses, analysis.StoredFileName);
        if (path is null) return NotFound();
        Response.Headers.XContentTypeOptions = "nosniff";
        return PhysicalFile(path, UploadInspector.ContentTypeFor(analysis.FileFormat), enableRangeProcessing: true);
    }

    private Task<DesignAnalysis?> LoadAnalysis(int id) => db.DesignAnalyses.AsNoTracking()
        .Include(x => x.ServiceCategory)
        .Include(x => x.ServiceItem)
        .Include(x => x.Enquiry)
        .Include(x => x.CustomerDesign)
        .FirstOrDefaultAsync(x => x.Id == id);

    private async Task ValidateJob(DesignCheckForm form)
    {
        if (settings.Find(form.PrintProfileKey) is null)
            ModelState.AddModelError(nameof(form.PrintProfileKey), "Choose a printing type.");
        if (!DesignUnits.All.Contains(form.Unit))
            ModelState.AddModelError(nameof(form.Unit), "Choose mm, cm or inches.");
        if (form.PrintWidth is null)
            ModelState.AddModelError(nameof(form.PrintWidth), "Enter the final printed width.");
        if (form.PrintHeight is null)
            ModelState.AddModelError(nameof(form.PrintHeight), "Enter the final printed height.");
        if (form.ServiceCategoryId.HasValue && !await db.ServiceCategories.AnyAsync(x => x.Id == form.ServiceCategoryId))
            ModelState.AddModelError(nameof(form.ServiceCategoryId), "Choose a valid printing category.");
        if (form.ServiceItemId.HasValue && !await db.ServiceItems.AnyAsync(x => x.Id == form.ServiceItemId))
            ModelState.AddModelError(nameof(form.ServiceItemId), "Choose a valid product or service.");
    }

    private async Task LoadLists()
    {
        ViewBag.Categories = await db.ServiceCategories.AsNoTracking().OrderBy(x => x.Name).ToListAsync();
        ViewBag.Services = await db.ServiceItems.AsNoTracking().Include(x => x.Category).OrderBy(x => x.Title).ToListAsync();
        ViewBag.Materials = await db.Materials.AsNoTracking().OrderBy(x => x.Name).Select(x => x.Name).ToListAsync();
        ViewBag.Profiles = settings.Profiles;
        ViewBag.MaxUploadMb = settings.MaxUploadMb;
    }
}
