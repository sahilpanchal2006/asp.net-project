using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using Microsoft.AspNetCore.Identity;

namespace GrowSaleProducts.Services;

// Writes the in-app messages behind the bell icon.
public class NotificationService(ApplicationDbContext db, UserManager<IdentityUser> users)
{
    public async Task NotifyAsync(string? userId, string title, string message, string? url = null)
    {
        // Phone customers and unassigned jobs have no user to notify.
        if (string.IsNullOrEmpty(userId)) return;
        db.Notifications.Add(new Notification { UserId = userId, Title = title, Message = Trim(message), Url = url });
        await db.SaveChangesAsync();
    }

    public async Task NotifyRoleAsync(string role, string title, string message, string? url = null)
    {
        foreach (var user in await users.GetUsersInRoleAsync(role))
            db.Notifications.Add(new Notification { UserId = user.Id, Title = title, Message = Trim(message), Url = url });
        await db.SaveChangesAsync();
    }

    private static string Trim(string message) => message.Length <= 300 ? message : message[..297] + "...";
}

// Records who did what. Only the Admin can read these rows.
public class AuditService(ApplicationDbContext db, IHttpContextAccessor http)
{
    public async Task LogAsync(string action, string entityType, object? entityId, string? details = null)
    {
        db.AuditLogs.Add(new AuditLog
        {
            UserName = http.HttpContext?.User.Identity?.Name ?? "System",
            Action = action,
            EntityType = entityType,
            EntityId = entityId?.ToString(),
            Details = details is { Length: > 500 } ? details[..500] : details
        });
        await db.SaveChangesAsync();
    }
}
