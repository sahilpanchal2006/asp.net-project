using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using GrowSaleProducts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = AppRoles.Admin)]
public class UsersController(ApplicationDbContext db, UserManager<IdentityUser> users, AuditService audit) : Controller
{
    public class UserRow
    {
        public string Id { get; set; } = "";
        public string Email { get; set; } = "";
        public string FullName { get; set; } = "";
        public string? Phone { get; set; }
        public string Role { get; set; } = "";
        public bool IsActive { get; set; }
    }

    public async Task<IActionResult> Index(string? role, string? search)
    {
        var profiles = await db.UserProfiles.AsNoTracking().ToDictionaryAsync(x => x.UserId);
        var roleByUser = await (from userRole in db.UserRoles
                                join identityRole in db.Roles on userRole.RoleId equals identityRole.Id
                                select new { userRole.UserId, identityRole.Name })
            .GroupBy(x => x.UserId).Select(group => new { UserId = group.Key, Name = group.Min(x => x.Name) })
            .ToDictionaryAsync(x => x.UserId, x => x.Name ?? "");

        var rows = (await db.Users.AsNoTracking().ToListAsync()).Select(user =>
        {
            var rawRole = roleByUser.GetValueOrDefault(user.Id) ?? "";
            var normalizedRole = (rawRole == AppRoles.Designer || rawRole == AppRoles.ProductionStaff)
                ? AppRoles.DesignAndProduction
                : rawRole;
            return new UserRow
            {
                Id = user.Id,
                Email = user.Email ?? "",
                FullName = profiles.GetValueOrDefault(user.Id)?.FullName ?? "",
                Phone = profiles.GetValueOrDefault(user.Id)?.Phone,
                Role = normalizedRole,
                IsActive = user.LockoutEnd is null || user.LockoutEnd < DateTimeOffset.UtcNow
            };
        });

        if (!string.IsNullOrEmpty(role))
        {
            if (role == AppRoles.DesignAndProduction)
                rows = rows.Where(x => x.Role == AppRoles.DesignAndProduction || x.Role == AppRoles.Designer || x.Role == AppRoles.ProductionStaff);
            else if (AppRoles.All.Contains(role))
                rows = rows.Where(x => x.Role == role);
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            rows = rows.Where(x => x.Email.Contains(term, StringComparison.OrdinalIgnoreCase) || x.FullName.Contains(term, StringComparison.OrdinalIgnoreCase));
        }
        ViewBag.Role = role;
        ViewBag.Search = search;
        return View(rows.OrderBy(x => Array.IndexOf(AppRoles.All, x.Role)).ThenBy(x => x.Email).ToList());
    }

    [HttpGet]
    public IActionResult Create() => View("Form", new UserForm());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(UserForm form)
    {
        if (!AppRoles.All.Contains(form.Role)) ModelState.AddModelError(nameof(form.Role), "Choose a valid role.");
        if (string.IsNullOrEmpty(form.Password)) ModelState.AddModelError(nameof(form.Password), "Set a starting password.");
        if (!ModelState.IsValid) return View("Form", form);

        var user = new IdentityUser { UserName = form.Email, Email = form.Email, EmailConfirmed = true };
        var result = await users.CreateAsync(user, form.Password!);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors) ModelState.AddModelError("", error.Description);
            return View("Form", form);
        }

        await users.AddToRoleAsync(user, form.Role);
        db.UserProfiles.Add(new UserProfile { UserId = user.Id, FullName = form.FullName, Phone = form.Phone });
        await db.SaveChangesAsync();
        await audit.LogAsync("Created user", "User", user.Email, AppRoles.DisplayName(form.Role));
        TempData["Success"] = $"{form.FullName} can now log in as {AppRoles.DisplayName(form.Role)}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFound();
        var profile = await db.UserProfiles.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == id);
        var roles = await users.GetRolesAsync(user);
        var rawRole = roles.FirstOrDefault() ?? "";
        var userRole = (rawRole == AppRoles.Designer || rawRole == AppRoles.ProductionStaff)
            ? AppRoles.DesignAndProduction
            : rawRole;
        return View("Form", new UserForm { Id = id, Email = user.Email ?? "", FullName = profile?.FullName ?? "", Phone = profile?.Phone, Role = userRole });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(string id, UserForm form)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFound();
        if (!AppRoles.All.Contains(form.Role)) ModelState.AddModelError(nameof(form.Role), "Choose a valid role.");

        var currentRoles = await users.GetRolesAsync(user);
        // Stops an administrator from locking themselves, and possibly everyone, out of this page.
        if (id == User.UserId() && form.Role != AppRoles.Admin) ModelState.AddModelError(nameof(form.Role), "You cannot remove your own Admin role.");
        form.Id = id;
        if (!ModelState.IsValid) return View("Form", form);

        if (!string.Equals(user.Email, form.Email, StringComparison.OrdinalIgnoreCase))
        {
            var emailResult = await users.SetEmailAsync(user, form.Email);
            var nameResult = emailResult.Succeeded ? await users.SetUserNameAsync(user, form.Email) : emailResult;
            if (!nameResult.Succeeded)
            {
                foreach (var error in nameResult.Errors) ModelState.AddModelError("", error.Description);
                return View("Form", form);
            }
        }

        if (!string.IsNullOrEmpty(form.Password))
        {
            var token = await users.GeneratePasswordResetTokenAsync(user);
            var passwordResult = await users.ResetPasswordAsync(user, token, form.Password);
            if (!passwordResult.Succeeded)
            {
                foreach (var error in passwordResult.Errors) ModelState.AddModelError(nameof(form.Password), error.Description);
                return View("Form", form);
            }
        }

        if (!currentRoles.SequenceEqual([form.Role]))
        {
            await users.RemoveFromRolesAsync(user, currentRoles);
            await users.AddToRoleAsync(user, form.Role);
            // Forces the person's current login to pick up the new role.
            await users.UpdateSecurityStampAsync(user);
            await audit.LogAsync("Changed role", "User", user.Email, $"{string.Join(",", currentRoles)} to {form.Role}");
        }

        var profile = await db.UserProfiles.FirstOrDefaultAsync(x => x.UserId == id);
        if (profile is null)
        {
            profile = new UserProfile { UserId = id };
            db.UserProfiles.Add(profile);
        }
        profile.FullName = form.FullName;
        profile.Phone = form.Phone;
        await db.SaveChangesAsync();

        await audit.LogAsync("Edited user", "User", user.Email);
        TempData["Success"] = $"{form.FullName} updated.";
        return RedirectToAction(nameof(Index));
    }

    // Accounts are deactivated rather than deleted, because orders and invoices point to them.
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleActive(string id)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFound();
        if (id == User.UserId())
        {
            TempData["Error"] = "You cannot deactivate your own account.";
            return RedirectToAction(nameof(Index));
        }

        var isActive = user.LockoutEnd is null || user.LockoutEnd < DateTimeOffset.UtcNow;
        await users.SetLockoutEnabledAsync(user, true);
        await users.SetLockoutEndDateAsync(user, isActive ? DateTimeOffset.MaxValue : null);
        await users.UpdateSecurityStampAsync(user);
        await audit.LogAsync(isActive ? "Deactivated user" : "Reactivated user", "User", user.Email);
        TempData["Success"] = $"{user.Email} is now {(isActive ? "deactivated" : "active")}.";
        return RedirectToAction(nameof(Index));
    }
}
