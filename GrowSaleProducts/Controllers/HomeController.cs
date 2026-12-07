using System.Security;
using System.Text;
using GrowSaleProducts.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Controllers;

public class HomeController(ApplicationDbContext db) : Controller
{
    public async Task<IActionResult> Index()
    {
        ViewBag.Featured = await db.ServiceItems.AsNoTracking().Include(x => x.Category).Where(x => x.IsFeatured).OrderBy(x => x.Id).Take(4).ToListAsync();
        ViewBag.Works = await db.PortfolioWorks.AsNoTracking().Include(x => x.ServiceItem).OrderByDescending(x => x.Id).Take(9).ToListAsync();
        ViewBag.Testimonials = await db.Testimonials.AsNoTracking()
            .Where(testimonial => testimonial.IsApproved)
            .OrderByDescending(testimonial => testimonial.Rating)
            .ThenByDescending(testimonial => testimonial.Id)
            .Take(3)
            .ToListAsync();
        return View();
    }

    public IActionResult About() => View();
    public IActionResult Contact() => View();
    public IActionResult Privacy() => View();
    public IActionResult Estimator() => View();

    public async Task<IActionResult> Faq() => View(await db.Faqs.AsNoTracking().OrderBy(x => x.DisplayOrder).ToListAsync());

    public IActionResult Error() => View();

    // Shown for 404 and similar errors. See UseStatusCodePagesWithReExecute in Program.cs.
    public IActionResult StatusPage(int code = 404)
    {
        ViewBag.Code = code;
        return View();
    }

    // Tells search engines about every public page, including database-driven ones.
    [Route("sitemap.xml")]
    public async Task<IActionResult> Sitemap()
    {
        var site = $"{Request.Scheme}://{Request.Host}";
        var paths = new List<string> { "/", "/Services", "/Works", "/Home/About", "/Home/Faq", "/Home/Contact", "/Home/Estimator", "/Track", "/Enquiry/Create" };
        paths.AddRange(await db.ServiceItems.AsNoTracking().Select(x => "/Services/Details/" + x.Slug).ToListAsync());

        var xml = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?><urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">");
        foreach (var path in paths) xml.Append($"<url><loc>{SecurityElement.Escape(site + path)}</loc></url>");
        xml.Append("</urlset>");
        return Content(xml.ToString(), "application/xml", Encoding.UTF8);
    }
}
