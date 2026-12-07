using System.ComponentModel.DataAnnotations;
using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GrowSaleProducts.Areas.Identity.Pages.Account;

public class RegisterModel(
    UserManager<IdentityUser> users,
    SignInManager<IdentityUser> signIn,
    ApplicationDbContext db) : PageModel
{
    [BindProperty] public InputModel Input { get; set; } = new();

    public string? ReturnUrl { get; set; }

    public class InputModel
    {
        [Required, StringLength(100), Display(Name = "Full name")] public string FullName { get; set; } = "";
        [Required, EmailAddress] public string Email { get; set; } = "";
        [Required, Phone, StringLength(20)] public string Phone { get; set; } = "";
        [Required, DataType(DataType.Password), StringLength(100, MinimumLength = 8)] public string Password { get; set; } = "";
    }

    public IActionResult OnGet(string? returnUrl = null)
    {
        ReturnUrl = returnUrl;
        return User.Identity?.IsAuthenticated == true ? LocalRedirect("~/") : Page();
    }

    public async Task<IActionResult> OnPostAsync(string? returnUrl = null)
    {
        ReturnUrl = returnUrl;
        if (!ModelState.IsValid) return Page();

        var user = new IdentityUser { UserName = Input.Email, Email = Input.Email };
        var result = await users.CreateAsync(user, Input.Password);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors) ModelState.AddModelError(string.Empty, error.Description);
            return Page();
        }

        // The public form can only ever create a Customer. Staff are added by the Admin.
        await users.AddToRoleAsync(user, AppRoles.Customer);
        db.UserProfiles.Add(new UserProfile { UserId = user.Id, FullName = Input.FullName, Phone = Input.Phone });
        await db.SaveChangesAsync();

        await signIn.SignInAsync(user, isPersistent: false);
        // Url.IsLocalUrl stops a crafted link from sending a new customer to another website.
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl : "~/Customer/Dashboard");
    }
}
