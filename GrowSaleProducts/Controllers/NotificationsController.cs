using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Controllers;

[Authorize]
public class NotificationsController(ApplicationDbContext db) : Controller
{
    public async Task<IActionResult> Index()
    {
        var userId = User.UserId();
        return View(await db.Notifications.AsNoTracking().Where(x => x.UserId == userId).OrderByDescending(x => x.Id).Take(50).ToListAsync());
    }

    // Marks it read, then goes to the page the notification is about.
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Open(int id)
    {
        var userId = User.UserId();
        var notification = await db.Notifications.FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId);
        if (notification is null) return NotFound();

        notification.IsRead = true;
        await db.SaveChangesAsync();
        return Url.IsLocalUrl(notification.Url) ? LocalRedirect(notification.Url) : RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllRead()
    {
        var userId = User.UserId();
        await db.Notifications.Where(x => x.UserId == userId && !x.IsRead).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.IsRead, true));
        return RedirectToAction(nameof(Index));
    }
}
