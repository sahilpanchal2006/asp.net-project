using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = AppRoles.Admin)]
public class AuditLogsController(ApplicationDbContext db) : Controller
{
    public async Task<IActionResult> Index(string? search, int page = 1)
    {
        const int pageSize = 30;
        var query = db.AuditLogs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(x => x.UserName.ToLower().Contains(term) || x.Action.ToLower().Contains(term)
                || (x.EntityId != null && x.EntityId.ToLower().Contains(term)) || (x.Details != null && x.Details.ToLower().Contains(term)));
        }

        var total = await query.CountAsync();
        ViewBag.TotalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
        page = Math.Clamp(page, 1, (int)ViewBag.TotalPages);
        ViewBag.Page = page;
        ViewBag.Search = search;
        return View(await query.OrderByDescending(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync());
    }
}
