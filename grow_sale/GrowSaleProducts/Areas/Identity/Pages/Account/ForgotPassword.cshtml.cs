using System.ComponentModel.DataAnnotations;
using System.Text.Encodings.Web;
using GrowSaleProducts.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GrowSaleProducts.Areas.Identity.Pages.Account;

public sealed class ForgotPasswordModel(
    UserManager<IdentityUser> users,
    IEmailSender emailSender,
    PasswordResetOtpStore otpStore,
    ILogger<ForgotPasswordModel> logger) : PageModel
{
    [BindProperty] public InputModel Input { get; set; } = new();
    [BindProperty] public int Step { get; set; } = 1;
    public string? StatusMessage { get; set; }
    public string? ErrorMessage { get; set; }

    public sealed class InputModel
    {
        [Required(ErrorMessage = "Please enter your email address.")]
        [EmailAddress(ErrorMessage = "Please enter a valid email address.")]
        public string Email { get; set; } = "";

        public string Code { get; set; } = "";

        [DataType(DataType.Password)]
        public string Password { get; set; } = "";

        [DataType(DataType.Password)]
        public string ConfirmPassword { get; set; } = "";
    }

    public void OnGet(string? email, int? step)
    {
        if (!string.IsNullOrWhiteSpace(email))
        {
            Input.Email = email.Trim();
        }
        if (step.HasValue && step.Value == 2)
        {
            Step = 2;
        }
    }

    public async Task<IActionResult> OnPostAsync(string? action)
    {
        if (action == "reset" || Step == 2)
        {
            return await HandleResetPasswordAsync();
        }
        return await HandleSendCodeAsync();
    }

    public async Task<IActionResult> OnPostSendCodeAsync()
    {
        return await HandleSendCodeAsync();
    }

    public async Task<IActionResult> OnPostResetPasswordAsync()
    {
        return await HandleResetPasswordAsync();
    }

    private async Task<IActionResult> HandleSendCodeAsync()
    {
        if (string.IsNullOrWhiteSpace(Input.Email))
        {
            ErrorMessage = "Please enter your email address.";
            Step = 1;
            return Page();
        }

        var targetEmail = Input.Email.Trim();
        var user = await users.FindByEmailAsync(targetEmail);
        if (user is null)
        {
            ErrorMessage = $"The account '{targetEmail}' is not registered on this website.";
            Step = 1;
            return Page();
        }

        try
        {
            var code = otpStore.Create(targetEmail);
            var safeCode = HtmlEncoder.Default.Encode(code);
            var htmlBody = $"""
                <div style="font-family: Arial, sans-serif; max-width: 580px; margin: 0 auto; border: 1px solid #e2ddd5; border-radius: 8px; overflow: hidden; background: #ffffff;">
                    <div style="background-color: #0f172a; padding: 24px; text-align: center; border-bottom: 3px solid #d81b60;">
                        <h2 style="color: #ffffff; margin: 0; font-size: 20px; letter-spacing: 1px;">GROW SALE PRODUCTS</h2>
                        <span style="color: #f59e0b; font-size: 11px; letter-spacing: 2px; text-transform: uppercase;">Account Recovery</span>
                    </div>
                    <div style="padding: 30px; color: #1e293b;">
                        <p style="font-size: 15px; line-height: 1.5;">Hello ({HtmlEncoder.Default.Encode(targetEmail)}),</p>
                        <p style="font-size: 15px; line-height: 1.5;">You requested a one-time verification code (OTP) to reset your password. Enter this code into the verification text box on the website:</p>
                        <div style="text-align: center; margin: 30px 0;">
                            <div style="display: inline-block; background-color: #f1ede6; border: 2px dashed #d81b60; border-radius: 8px; padding: 14px 28px; font-size: 32px; font-weight: bold; letter-spacing: 8px; color: #0f172a;">
                                {safeCode}
                            </div>
                        </div>
                        <p style="font-size: 13px; color: #64748b; line-height: 1.5;">
                            &bull; This verification code expires in <strong>10 minutes</strong>.<br>
                            &bull; After entering this code, you will be prompted to enter and confirm your new password.<br>
                            &bull; If you did not request this password reset, please ignore this email.
                        </p>
                    </div>
                    <div style="background-color: #faf9f6; padding: 16px; text-align: center; font-size: 12px; color: #8896a6; border-top: 1px solid #e2ddd5;">
                        Grow Sale Products &bull; Commercial Screen Printing &bull; Ahmedabad<br>
                        Support Helpline: 9724171394
                    </div>
                </div>
                """;

            await emailSender.SendEmailAsync(targetEmail, "Grow Sale Products: Password Reset Verification Code", htmlBody);
            logger.LogInformation("Password reset OTP sent to admin {Email}.", targetEmail);
            StatusMessage = $"Verification code sent to {targetEmail}! Check your inbox and spam folder, then enter the 6-digit code below.";
            Step = 2;
            return Page();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not send an administrator password reset code to {Email}.", targetEmail);
            ErrorMessage = $"Could not send verification email. Error: {ex.Message}";
            Step = 1;
        }
        return Page();
    }

    private async Task<IActionResult> HandleResetPasswordAsync()
    {
        Step = 2;
        var targetEmail = Input.Email?.Trim();
        if (string.IsNullOrWhiteSpace(targetEmail))
        {
            ErrorMessage = "Email address is required.";
            Step = 1;
            return Page();
        }

        if (string.IsNullOrWhiteSpace(Input.Code) || Input.Code.Trim().Length != 6)
        {
            ErrorMessage = "Please enter the 6-digit verification code sent to your email.";
            return Page();
        }

        if (string.IsNullOrWhiteSpace(Input.Password) || Input.Password.Length < 6)
        {
            ErrorMessage = "New password must be at least 6 characters.";
            return Page();
        }

        if (!string.Equals(Input.Password, Input.ConfirmPassword, StringComparison.Ordinal))
        {
            ErrorMessage = "The new password and confirmation password do not match.";
            return Page();
        }

        if (!otpStore.Verify(targetEmail, Input.Code.Trim()))
        {
            ErrorMessage = "The verification code is incorrect or has expired. Please check your email or request a new code.";
            return Page();
        }

        var user = await users.FindByEmailAsync(targetEmail);
        if (user is null)
        {
            ErrorMessage = "Account not found.";
            return Page();
        }

        var token = await users.GeneratePasswordResetTokenAsync(user);
        var result = await users.ResetPasswordAsync(user, token, Input.Password);
        if (!result.Succeeded)
        {
            ErrorMessage = string.Join("; ", result.Errors.Select(e => e.Description));
            return Page();
        }

        logger.LogInformation("Password successfully reset for admin {Email}.", targetEmail);
        return RedirectToPage("./ResetPasswordConfirmation");
    }
}
