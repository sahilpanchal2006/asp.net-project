using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.UI.Services;
using GrowSaleProducts.Data;
using GrowSaleProducts.Services;

var builder = WebApplication.CreateBuilder(args);

// Keep startup diagnostics in the command prompt. The Windows Event Log provider
// can throw when the current user does not have permission to write to the log.
builder.Logging.ClearProviders();
builder.Logging.AddConsole();

// Keep antiforgery and Identity cookies working when the default profile under
// the user's AppData folder is unavailable to this process.
var dataProtectionKeyDirectory = Path.Combine(builder.Environment.ContentRootPath, ".dataprotection-keys");
Directory.CreateDirectory(dataProtectionKeyDirectory);
var dataProtection = builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeyDirectory));
if (OperatingSystem.IsWindows())
{
    dataProtection.ProtectKeysWithDpapi();
}

// Add services to the container.
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
builder.Services.AddDbContext<ApplicationDbContext>(options =>
{
    if (builder.Configuration["DatabaseProvider"]?.Equals("SqlServer", StringComparison.OrdinalIgnoreCase) == true)
        options.UseSqlServer(connectionString);
    else
        options.UseSqlite(connectionString);
});
builder.Services.AddDatabaseDeveloperPageExceptionFilter();

builder.Services.AddDefaultIdentity<IdentityUser>(options =>
{
    options.SignIn.RequireConfirmedAccount = false;
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequireUppercase = true;
    options.Password.RequiredLength = 8;
    options.Password.RequiredUniqueChars = 1;
    // Slow down password guessing now that the public can register and log in.
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
})
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>();
// A deactivated user or changed role takes effect within a minute, not at the next login.
builder.Services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.FromMinutes(1));
builder.Services.AddMemoryCache();
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<PasswordResetOtpStore>();
builder.Services.AddTransient<IEmailSender, SmtpEmailSender>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<OrderWorkflowService>();
builder.Services.AddHttpClient<RazorpayGateway>(client => client.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddScoped<OnlinePaymentService>();
builder.Services.Configure<PrintCheckerOptions>(builder.Configuration.GetSection("PrintChecker"));
builder.Services.AddSingleton<DesignFileStore>();
builder.Services.AddSingleton<PrintDesignAnalyzer>();
builder.Services.AddScoped<DesignAnalysisService>();
builder.Services.AddScoped<DesignStudioService>();
builder.Services.AddScoped<ExpressPrintingService>();
builder.Services.AddControllersWithViews();
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Events.OnRedirectToLogin = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        }
        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }
        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };
});

var app = builder.Build();

if (args.Contains("--reset-admin-password", StringComparer.OrdinalIgnoreCase))
{
    using var resetScope = app.Services.CreateScope();
    await DbSeeder.SeedAsync(resetScope.ServiceProvider);
    await ResetAdminPasswordAsync(resetScope.ServiceProvider, app.Configuration);
    return;
}

var emailChangeIndex = Array.FindIndex(args, arg => arg.Equals("--change-admin-email-from", StringComparison.OrdinalIgnoreCase));
if (emailChangeIndex >= 0)
{
    if (emailChangeIndex + 1 >= args.Length)
        throw new InvalidOperationException("Provide the current admin email after --change-admin-email-from.");
    using var emailChangeScope = app.Services.CreateScope();
    var db = emailChangeScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    await db.Database.MigrateAsync();
    await ChangeAdminEmailAsync(emailChangeScope.ServiceProvider, app.Configuration, args[emailChangeIndex + 1]);
    return;
}

using (var scope = app.Services.CreateScope())
{
    await DbSeeder.SeedAsync(scope.ServiceProvider);
    // Only appsettings.Development.json turns this on, so production stays free of sample data.
    if (app.Configuration.GetValue<bool>("Demo:Enabled"))
        await DemoDataSeeder.SeedAsync(scope.ServiceProvider);
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

// Friendly pages for 404 and similar errors. The JSON API keeps its plain status codes.
app.UseWhen(
    context => !context.Request.Path.StartsWithSegments("/api"),
    branch => branch.UseStatusCodePagesWithReExecute("/Home/StatusPage", "?code={0}"));

app.UseHttpsRedirection();
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/uploads/designs", StringComparison.OrdinalIgnoreCase))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }

    // Our own Profile page replaces the template's account pages, which know nothing about UserProfile.
    if (context.Request.Path.StartsWithSegments("/Identity/Account/Manage", StringComparison.OrdinalIgnoreCase))
    {
        context.Response.Redirect("/Profile");
        return;
    }

    await next();
});
var contentTypeProvider = new FileExtensionContentTypeProvider();
contentTypeProvider.Mappings[".avif"] = "image/avif";
app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = contentTypeProvider });

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}");
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");
app.MapRazorPages();

app.Run();

static async Task ResetAdminPasswordAsync(IServiceProvider services, IConfiguration configuration)
{
    var email = configuration["Admin:Email"];
    if (string.IsNullOrWhiteSpace(email))
        throw new InvalidOperationException("Set Admin:Email in configuration before resetting the administrator password.");

    Console.WriteLine($"Resetting the administrator password for {email}.");
    var password = ReadHiddenPassword("New password: ");
    var confirmation = ReadHiddenPassword("Confirm new password: ");
    if (!string.Equals(password, confirmation, StringComparison.Ordinal))
        throw new InvalidOperationException("The passwords do not match. No changes were made.");

    var users = services.GetRequiredService<UserManager<IdentityUser>>();
    var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
    var admin = await users.FindByEmailAsync(email);
    if (admin is null)
    {
        admin = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
        var createResult = await users.CreateAsync(admin, password);
        if (!createResult.Succeeded)
            throw new InvalidOperationException(string.Join(Environment.NewLine, createResult.Errors.Select(error => error.Description)));
    }
    else
    {
        var token = await users.GeneratePasswordResetTokenAsync(admin);
        var resetResult = await users.ResetPasswordAsync(admin, token, password);
        if (!resetResult.Succeeded)
            throw new InvalidOperationException(string.Join(Environment.NewLine, resetResult.Errors.Select(error => error.Description)));
    }

    if (!await roles.RoleExistsAsync("Admin"))
        await roles.CreateAsync(new IdentityRole("Admin"));
    if (!await users.IsInRoleAsync(admin, "Admin"))
    {
        var roleResult = await users.AddToRoleAsync(admin, "Admin");
        if (!roleResult.Succeeded)
            throw new InvalidOperationException(string.Join(Environment.NewLine, roleResult.Errors.Select(error => error.Description)));
    }

    Console.WriteLine("Administrator password updated successfully. You can now sign in to the admin panel.");
}

static async Task ChangeAdminEmailAsync(IServiceProvider services, IConfiguration configuration, string previousEmail)
{
    var newEmail = configuration["Admin:Email"];
    if (string.IsNullOrWhiteSpace(newEmail))
        throw new InvalidOperationException("Set Admin:Email to the new address before changing the account.");
    var users = services.GetRequiredService<UserManager<IdentityUser>>();
    var admin = await users.FindByEmailAsync(previousEmail);
    if (admin is null)
    {
        var admins = await users.GetUsersInRoleAsync("Admin");
        if (admins.Count == 1) admin = admins[0];
    }
    if (admin is null || !await users.IsInRoleAsync(admin, "Admin"))
        throw new InvalidOperationException("The current email does not belong to an Admin account.");
    var existing = await users.FindByEmailAsync(newEmail);
    if (existing is not null && existing.Id != admin.Id)
        throw new InvalidOperationException("The new email is already assigned to another account.");

    var emailResult = await users.SetEmailAsync(admin, newEmail);
    if (!emailResult.Succeeded)
        throw new InvalidOperationException(string.Join(Environment.NewLine, emailResult.Errors.Select(error => error.Description)));
    var usernameResult = await users.SetUserNameAsync(admin, newEmail);
    if (!usernameResult.Succeeded)
        throw new InvalidOperationException(string.Join(Environment.NewLine, usernameResult.Errors.Select(error => error.Description)));

    Console.WriteLine($"Administrator sign-in and recovery email changed to {newEmail}.");
}

static string ReadHiddenPassword(string prompt)
{
    Console.Write(prompt);
    var password = new System.Text.StringBuilder();
    while (true)
    {
        var key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Enter)
        {
            Console.WriteLine();
            return password.ToString();
        }
        if (key.Key == ConsoleKey.Backspace && password.Length > 0)
        {
            password.Length--;
            continue;
        }
        if (!char.IsControl(key.KeyChar)) password.Append(key.KeyChar);
    }
}
