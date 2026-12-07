using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Controllers;

[Authorize]
public class ProfileController(ApplicationDbContext db, UserManager<IdentityUser> users, SignInManager<IdentityUser> signIn) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var userId = User.UserId();
        var profile = await db.UserProfiles.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId);
        return View(new ProfileForm
        {
            FullName = profile?.FullName ?? "",
            Phone = profile?.Phone,
            CompanyName = profile?.CompanyName,
            Address = profile?.Address,
            GstNumber = profile?.GstNumber
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(ProfileForm form)
    {
        if (!ModelState.IsValid) return View(form);

        var userId = User.UserId();
        var profile = await db.UserProfiles.FirstOrDefaultAsync(x => x.UserId == userId);
        if (profile is null)
        {
            // Admin accounts made before profiles existed get one the first time they save.
            profile = new UserProfile { UserId = userId };
            db.UserProfiles.Add(profile);
        }
        profile.FullName = form.FullName;
        profile.Phone = form.Phone;
        profile.CompanyName = form.CompanyName;
        profile.Address = form.Address;
        profile.GstNumber = form.GstNumber;
        await db.SaveChangesAsync();

        TempData["Success"] = "Your profile was saved.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword([Bind(Prefix = "Password")] ChangePasswordForm form)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Check the password fields. The new password needs at least 8 characters and both entries must match.";
            return RedirectToAction(nameof(Index));
        }

        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();

        var result = await users.ChangePasswordAsync(user, form.CurrentPassword, form.NewPassword);
        if (!result.Succeeded)
        {
            TempData["Error"] = string.Join(" ", result.Errors.Select(x => x.Description));
            return RedirectToAction(nameof(Index));
        }

        // Changing the password resets the security stamp, so the login cookie must be renewed.
        await signIn.RefreshSignInAsync(user);
        TempData["Success"] = "Your password was changed.";
        return RedirectToAction(nameof(Index));
    }
}
