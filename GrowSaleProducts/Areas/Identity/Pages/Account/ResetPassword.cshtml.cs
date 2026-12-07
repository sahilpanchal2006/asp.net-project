using System.ComponentModel.DataAnnotations;
using GrowSaleProducts.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GrowSaleProducts.Areas.Identity.Pages.Account;

public sealed class ResetPasswordModel(
    UserManager<IdentityUser> users,
    PasswordResetOtpStore otpStore) : PageModel
{
    [BindProperty] public InputModel Input { get; set; } = new();
    [TempData] public string? StatusMessage { get; set; }

    public sealed class InputModel
    {
        [Required(ErrorMessage = "Email address is required."), EmailAddress]
        public string Email { get; set; } = "";

        [Required(ErrorMessage = "Please enter the 6-digit verification code.")]
        [RegularExpression("^[0-9]{6}$", ErrorMessage = "Enter the six-digit code from your email.")]
        public string Code { get; set; } = "";

        [Required(ErrorMessage = "Please enter a new password.")]
        [DataType(DataType.Password), MinLength(6, ErrorMessage = "Password must be at least 6 characters.")]
        public string Password { get; set; } = "";

        [Required(ErrorMessage = "Please confirm your new password.")]
        [DataType(DataType.Password), Compare(nameof(Password), ErrorMessage = "The password and confirmation password do not match.")]
        public string ConfirmPassword { get; set; } = "";
    }

    public IActionResult OnGet(string? email)
    {
        Input.Email = email?.Trim() ?? "";
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid) return Page();
        var targetEmail = Input.Email?.Trim();
        if (string.IsNullOrWhiteSpace(targetEmail))
        {
            ModelState.AddModelError(string.Empty, "Email address is required.");
            return Page();
        }

        var user = await users.FindByEmailAsync(targetEmail);
        if (user is null)
        {
            ModelState.AddModelError(string.Empty, "The account could not be found.");
            return Page();
        }

        if (!otpStore.Verify(targetEmail, Input.Code.Trim()))
        {
            ModelState.AddModelError(string.Empty, "The verification code is invalid or has expired. Please request a new code.");
            return Page();
        }

        var token = await users.GeneratePasswordResetTokenAsync(user);
        var result = await users.ResetPasswordAsync(user, token, Input.Password);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors) ModelState.AddModelError(string.Empty, error.Description);
            return Page();
        }
        return RedirectToPage("./ResetPasswordConfirmation");
    }
}
