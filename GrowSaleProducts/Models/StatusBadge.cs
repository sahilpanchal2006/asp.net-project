namespace GrowSaleProducts.Models;

// Keeps status colours the same on every page.
public static class StatusBadge
{
    public static string For(string? status) => status switch
    {
        "New" or "Draft" or "Unpaid" or "Pending" or "Awaiting Payment" => "bg-warning text-dark",
        "Contacted" or "Sent" or "Confirmed" or "In Design" or "Partly Paid" => "bg-info text-dark",
        "Quoted" or "Proof Approval" or "Changes Requested" => "bg-primary",
        "In Production" or "Quality Check" or "In Order" => "bg-dark",
        "Ready for Pickup" or "Completed" or "Accepted" or "Delivered" or "Paid" or "Approved" => "bg-success",
        "Rejected" or "Cancelled" => "bg-danger",
        _ => "bg-secondary"
    };
}
