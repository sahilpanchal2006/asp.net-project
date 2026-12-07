using System.Security.Claims;

namespace GrowSaleProducts.Models;

// One place for role names, so a typo cannot silently open or close a page.
public static class AppRoles
{
    public const string Admin = "Admin";
    public const string DesignAndProduction = "DesignAndProduction";
    public const string Customer = "Customer";

    // Legacy role names kept for backward-compatibility checks and smooth migration
    public const string Designer = "Designer";
    public const string ProductionStaff = "ProductionStaff";

    // Used in [Authorize(Roles = ...)], where a comma means "any of these roles".
    public const string AllStaff = "Admin,DesignAndProduction,Designer,ProductionStaff";

    public static readonly string[] ActiveRoles = [Admin, DesignAndProduction, Customer];
    public static readonly string[] All = [Admin, DesignAndProduction, Customer];
    public static readonly string[] Staff = [Admin, DesignAndProduction];

    public static string DisplayName(string? role) => role switch
    {
        Admin => "Administrator",
        DesignAndProduction => "Design & Production",
        Designer => "Design & Production",
        ProductionStaff => "Design & Production",
        Customer => "Customer",
        _ => "No role"
    };

    public static bool IsStaff(this ClaimsPrincipal user) =>
        user.IsInRole(Admin) || user.IsInRole(DesignAndProduction) || user.IsInRole(Designer) || user.IsInRole(ProductionStaff);

    public static bool IsDesignAndProduction(this ClaimsPrincipal user) =>
        user.IsInRole(DesignAndProduction) || user.IsInRole(Designer) || user.IsInRole(ProductionStaff);

    public static string UserId(this ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

    // Friendly label for the role the user holds, shown in the staff sidebar.
    public static string RoleLabel(this ClaimsPrincipal user) => DisplayName(All.FirstOrDefault(user.IsInRole) ?? (user.IsDesignAndProduction() ? DesignAndProduction : null));
}
