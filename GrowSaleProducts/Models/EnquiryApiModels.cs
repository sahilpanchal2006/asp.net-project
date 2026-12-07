using System.ComponentModel.DataAnnotations;

namespace GrowSaleProducts.Models;

public sealed class EnquiryRequest
{
    [Required, StringLength(100)]
    public string ClientName { get; set; } = "";

    [StringLength(150)]
    public string? CompanyName { get; set; }

    [Required, Phone]
    public string Phone { get; set; } = "";

    [EmailAddress]
    public string? Email { get; set; }

    [Required]
    public int? ServiceItemId { get; set; }

    [Required, Range(1, 1_000_000)]
    public int? Quantity { get; set; }

    [StringLength(150)]
    public string? MaterialType { get; set; }

    [StringLength(1500)]
    public string? Message { get; set; }
}

public sealed class EnquiryStatusRequest
{
    [Required, StringLength(20)]
    public string Status { get; set; } = "";
}
