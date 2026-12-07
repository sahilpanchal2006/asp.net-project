using GrowSaleProducts.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Controllers;

public class ServicesController(ApplicationDbContext db) : Controller
{
    public async Task<IActionResult> Index() => View(await db.ServiceCategories
        .AsNoTracking()
        .Include(category => category.Services.OrderByDescending(service => service.IsFeatured).ThenBy(service => service.Title))
        .OrderBy(category => category.Name)
        .ToListAsync());

    // Gives each service a readable address, such as /Services/Details/custom-apparel-printing.
    [Route("Services/Details/{slug?}")]
    public async Task<IActionResult> Details(string slug)
    {
        var service = await db.ServiceItems.AsNoTracking().Include(x => x.Category).FirstOrDefaultAsync(x => x.Slug == slug);
        if (service is null) return NotFound();
        ViewBag.Works = await db.PortfolioWorks.AsNoTracking()
            .Where(x => x.ServiceItemId == service.Id)
            .OrderByDescending(x => x.CompletionDate)
            .ThenByDescending(x => x.Id)
            .Take(6)
            .ToListAsync();
        return View(service);
    }
}
