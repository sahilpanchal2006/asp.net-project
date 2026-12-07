using GrowSaleProducts.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Controllers;

public class WorksController(ApplicationDbContext db) : Controller
{
    public async Task<IActionResult> Index() => View(await db.PortfolioWorks
        .AsNoTracking()
        .Include(x => x.ServiceItem)
        .ThenInclude(x => x!.Category)
        .OrderByDescending(x => x.CompletionDate)
        .ThenByDescending(x => x.Id)
        .ToListAsync());

    public async Task<IActionResult> Details(int id)
    {
        var work = await db.PortfolioWorks.AsNoTracking()
            .Include(x => x.ServiceItem)
            .ThenInclude(x => x!.Category)
            .FirstOrDefaultAsync(x => x.Id == id);

        return work is null ? NotFound() : View(work);
    }
}
