using System.ComponentModel.DataAnnotations;
using GrowSaleProducts.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GrowSaleProducts.Areas.Identity.Pages.Account;

public class LoginModel(
    SignInManager<IdentityUser> signInManager,
    UserManager<IdentityUser> users,
    ILogger<LoginModel> logger) : PageModel
{
    [BindProperty]
    public InputModel Input { get; set; } = new();

    public string? ReturnUrl { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public class InputModel
    {
        [Required(ErrorMessage = "Please enter your email address.")]
        [EmailAddress(ErrorMessage = "Please enter a valid email address.")]
        public string Email { get; set; } = "";

        [Required(ErrorMessage = "Please enter your password.")]
        [StringLength(100, MinimumLength = 6, ErrorMessage = "Password must be between 6 and 100 characters.")]
        [DataType(DataType.Password)]
        public string Password { get; set; } = "";

        [Display(Name = "Remember me on this device")]
        public bool RememberMe { get; set; }
    }

    public async Task OnGetAsync(string? returnUrl = null)
    {
        if (!string.IsNullOrEmpty(ErrorMessage))
        {
            ModelState.AddModelError(string.Empty, ErrorMessage);
        }

        // Clear existing external cookie to ensure clean login
        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);

        ReturnUrl = returnUrl;
    }

    public async Task<IActionResult> OnPostAsync(string? returnUrl = null)
    {
        ReturnUrl = returnUrl;

        if (ModelState.IsValid)
        {
            var result = await signInManager.PasswordSignInAsync(Input.Email, Input.Password, Input.RememberMe, lockoutOnFailure: true);
            if (result.Succeeded)
            {
                logger.LogInformation("User logged in: {Email}", Input.Email);
                return LocalRedirect(string.IsNullOrEmpty(returnUrl) ? await HomeForRoleAsync() : returnUrl);
            }
            if (result.IsLockedOut)
            {
                logger.LogWarning("Account locked out: {Email}", Input.Email);
                ModelState.AddModelError(string.Empty, "This account is locked or deactivated. Try again later or contact the administrator.");
                return Page();
            }
            else
            {
                ModelState.AddModelError(string.Empty, "Invalid login credentials. Please verify your email and password.");
                return Page();
            }
        }

        return Page();
    }

    // Each kind of user lands on the part of the site made for them.
    private async Task<string> HomeForRoleAsync()
    {
        var user = await users.FindByEmailAsync(Input.Email);
        if (user is null) return Url.Content("~/");
        var roles = await users.GetRolesAsync(user);
        if (roles.Any(r => AppRoles.Staff.Contains(r) || r == AppRoles.Designer || r == AppRoles.ProductionStaff)) return Url.Content("~/Admin/Dashboard");
        return roles.Contains(AppRoles.Customer) ? Url.Content("~/Customer/Dashboard") : Url.Content("~/");
    }
}
