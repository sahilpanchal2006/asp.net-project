using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Controllers.Api;

[ApiController]
[Authorize(Roles = AppRoles.Admin)]
[Route("api/enquiries")]
public class EnquiriesController(ApplicationDbContext db) : ControllerBase
{
    private static readonly string[] ValidStatuses = ["New", "Contacted", "Quoted", "Completed"];

    [HttpGet]
    public async Task<ActionResult<IEnumerable<Enquiry>>> GetAll(CancellationToken cancellationToken)
    {
        return Ok(await db.Enquiries.AsNoTracking()
            .Include(x => x.ServiceItem)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(cancellationToken));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<Enquiry>> Get(int id, CancellationToken cancellationToken)
    {
        var enquiry = await db.Enquiries.AsNoTracking()
            .Include(x => x.ServiceItem)
            .SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        return enquiry is null ? NotFound() : Ok(enquiry);
    }

    [HttpPost]
    public async Task<ActionResult<Enquiry>> Create(EnquiryRequest request, CancellationToken cancellationToken)
    {
        if (request.ServiceItemId == 0 && string.IsNullOrWhiteSpace(request.Message))
            return ValidationProblem("Please describe your custom project.");
        if (request.ServiceItemId < 0)
            return ValidationProblem("The selected service is invalid.");
        if (request.ServiceItemId > 0 &&
            !await db.ServiceItems.AnyAsync(x => x.Id == request.ServiceItemId.Value, cancellationToken))
            return ValidationProblem("The selected service does not exist.");

        var enquiry = new Enquiry
        {
            ClientName = request.ClientName,
            CompanyName = request.CompanyName,
            Phone = request.Phone,
            Email = request.Email,
            ServiceItemId = request.ServiceItemId > 0 ? request.ServiceItemId : null,
            Quantity = request.Quantity,
            MaterialType = request.MaterialType,
            Message = request.Message,
            Status = "New"
        };
        db.Enquiries.Add(enquiry);
        await db.SaveChangesAsync(cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = enquiry.Id }, enquiry);
    }

    [HttpPatch("{id:int}/status")]
    public async Task<IActionResult> UpdateStatus(int id, EnquiryStatusRequest request, CancellationToken cancellationToken)
    {
        if (!ValidStatuses.Contains(request.Status, StringComparer.OrdinalIgnoreCase))
            return ValidationProblem("Status must be New, Contacted, Quoted or Completed.");
        var enquiry = await db.Enquiries.FindAsync([id], cancellationToken);
        if (enquiry is null) return NotFound();
        var status = ValidStatuses.First(x => x.Equals(request.Status, StringComparison.OrdinalIgnoreCase));
        if (status == enquiry.Status) return NoContent();
        // Every other status follows the enquiry's quotations and order, and never moves back.
        if (status != EnquiryStatuses.Contacted || enquiry.Status != EnquiryStatuses.New)
            return ValidationProblem("Only a New enquiry can be changed by hand, to Contacted.");
        enquiry.Status = status;
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

}
