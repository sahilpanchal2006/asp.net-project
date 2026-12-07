using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using GrowSaleProducts.Models;

namespace GrowSaleProducts.Data;

public static class DbSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        await db.Database.MigrateAsync();
        var configuration = services.GetRequiredService<IConfiguration>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("GrowSaleProducts.Seeding");
        var businessPhone = configuration["Business:DisplayPhone"] ?? configuration["Business:Phone"] ?? "9724171394";
        var businessAddress = configuration["Business:Address"] ?? "Rakhial, Ahmedabad, Gujarat, India";
        var businessHours = configuration["Business:OpeningHours"] ?? "Please contact us for current opening hours.";
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in new[] { AppRoles.Admin, AppRoles.DesignAndProduction, AppRoles.Customer, AppRoles.Designer, AppRoles.ProductionStaff })
            if (!await roles.RoleExistsAsync(role)) await roles.CreateAsync(new IdentityRole(role));

        var users = services.GetRequiredService<UserManager<IdentityUser>>();

        // Migrate any users holding legacy Designer or ProductionStaff roles to DesignAndProduction
        foreach (var legacyRole in new[] { AppRoles.Designer, AppRoles.ProductionStaff })
        {
            var legacyUsers = await users.GetUsersInRoleAsync(legacyRole);
            foreach (var u in legacyUsers)
            {
                if (!await users.IsInRoleAsync(u, AppRoles.DesignAndProduction))
                    await users.AddToRoleAsync(u, AppRoles.DesignAndProduction);
                await users.RemoveFromRoleAsync(u, legacyRole);
            }
        }

        await SeedDefaultUsersAsync(db, users, configuration, logger);
        await CorrectEnquiryStatusesAsync(db);

        // Master category definitions
        var categoryDefinitions = new (string Name, string Description)[]
        {
            ("Digital Printing", "Short-run, full-colour printing for cards, invitations, stationery and other paper products."),
            ("Screen Printing", "Durable mesh-screen printing for apparel, textiles, cards and specialty substrates."),
            ("Sublimation Printing", "Heat-transfer printing for apparel, mugs, bottles and other coated merchandise."),
            ("UV & Flatbed Printing", "Direct-to-substrate printing on acrylic, PVC, vinyl, glass, metal and other rigid materials."),
            ("Large Format & Signage Printing", "Large-format flex, banners, standees and illuminated LED signage."),
            ("Packaging Printing", "Stencil and screen printing for non-woven bags, pouches and packaging materials.")
        };

        foreach (var cat in categoryDefinitions)
        {
            var slug = Slug(cat.Name);
            var existingCat = await db.ServiceCategories.FirstOrDefaultAsync(c => c.Slug == slug || c.Name == cat.Name);
            if (existingCat == null)
            {
                db.ServiceCategories.Add(new ServiceCategory
                {
                    Name = cat.Name,
                    Slug = slug,
                    Description = cat.Description
                });
            }
        }
        await db.SaveChangesAsync();

        var categories = await db.ServiceCategories.ToDictionaryAsync(c => c.Name);

        // Master service item definitions with official names used on the internet
        var serviceDefinitions = new (string Title, string CatName, string Short, string Full, string Image, bool Featured)[]
        {
            (
                "Business Cards & Visiting Cards Printing",
                "Digital Printing",
                "Matte, gloss, velvet-touch, raised spot UV, embossed and gold foil visiting cards for business professionals and corporate branding.",
                "Make an unforgettable first impression with our premium corporate visiting cards and business cards. We offer single and double-sided printing on 350 GSM to 450 GSM velvet-finish and metallic cardstock. Customize with thermal matte or high-gloss lamination, precision raised spot UV accents, metallic gold and silver foil stamping, embossed lettering, and rounded corner cuts. Perfect for business owners, corporate executives, and professional branding.",
                "/images/catalog/visitingcard.jpg",
                true
            ),
            (
                "Custom Invitation Cards & Wedding Stationery",
                "Digital Printing",
                "Luxury wedding invitations, corporate event cards, inauguration stationery, and metallic foil designer invites.",
                "Craft breathtaking invitation cards for royal weddings, corporate gala ceremonies, business inaugurations, and festive celebrations. Printed on imported shimmer boards, heavy textured handmade cardstock, with precision silk screen serigraphy, hot gold, copper and rose-gold foil stamping, intricate laser-cut floral motifs, and bespoke matching envelopes with wax seal monograms.",
                "/images/catalog/invitation.jpg",
                true
            ),
            (
                "Carbonless NCR Bill Books & Invoice Books",
                "Digital Printing",
                "Duplicate & triplicate carbonless bill books, GST tax invoice pads, challans, and cash receipts with sequential numbering.",
                "Streamline your commercial billing and documentation with customized carbonless (NCR) invoice and bill books. Printed on superior multi-part carbonless paper (white top sheet, pink duplicate, yellow triplicate) with clear duplicate impressions without carbon paper. Includes custom company header, GSTIN details, sequential serial numbering (in red/black ink), crisp tear-off perforation lines, and durable hardbound book binding.",
                "/images/catalog/billbook.jpg",
                true
            ),
            (
                "Flex Banners & LED Glow Sign Boards",
                "Large Format & Signage Printing",
                "Heavy-duty outdoor frontlit flex banners, backlit LED glow sign boards, Star flex hoardings, and roll-up standees.",
                "Maximize your business visibility with high-impact outdoor and indoor signage solutions. We print heavy-duty frontlit flex banners with reinforced brass grommets for shop hoardings and roadside promotions, premium weatherproof Star flex for high-resolution graphics, 3D acrylic backlit LED glow sign board boxes for 24/7 illumination, and lightweight roll-up standees for trade shows and exhibitions.",
                "/images/catalog/banner.avif",
                true
            ),
            (
                "Custom Merchandise & Corporate Promotional Printing",
                "Sublimation Printing",
                "Branded ceramic coffee mugs, insulated water bottles, customized hoodies, caps, executive diaries, and corporate gift hampers.",
                "Turn everyday products into powerful brand ambassadors with customized corporate merchandise and promotional gifts. We deliver precision screen printing, rotary sublimation, and UV printing on drinkware (ceramic mugs, stainless steel vacuum flasks, sippers), apparel (hoodies, polo t-shirts, caps), and executive desk accessories (leatherette diaries, metal stylus pens, custom lanyards, keychains).",
                "/images/catalog/merchandise.webp",
                true
            ),
            (
                "Custom Apparel Printing",
                "Screen Printing",
                "Tailored designs, branding and graphics printed on various fabrics, cotton tees, hoodies and clothing.",
                "Tailored designs, branding and graphics printed on various fabrics and clothing. Share your material, quantity and artwork requirements for a tailored quote.",
                "/images/catalog/tshirtprint.jpg",
                true
            ),
            (
                "Garment Screen Printing",
                "Screen Printing",
                "Bulk and custom screen printing for readymade garments and textile panels.",
                "Bulk and custom screen printing for readymade garments and textile panels. Share your material, quantity and artwork requirements for a tailored quote.",
                "/images/catalog/uniform.jpg",
                false
            ),
            (
                "Flatbed Screen Printing",
                "UV & Flatbed Printing",
                "High-precision printing on flat substrates, textiles and industrial sheet materials.",
                "High-precision printing on flat substrates, textiles and industrial sheet materials. Share your material, quantity and artwork requirements for a tailored quote.",
                "/images/catalog/flatbed-uv-acrylic.jpg",
                true
            ),
            (
                "Silk Screen Printing Services",
                "Screen Printing",
                "Traditional commercial mesh screen printing for vibrant, long-lasting ink.",
                "Traditional commercial mesh screen printing for vibrant, long-lasting ink. Share your material, quantity and artwork requirements for a tailored quote.",
                "/images/catalog/silk-screen-printing.webp",
                true
            ),
            (
                "Serigraphy Printing Services",
                "Screen Printing",
                "Fine and commercial serigraphy for detailed multi-colour graphics.",
                "Fine and commercial serigraphy for detailed multi-colour graphics. Share your material, quantity and artwork requirements for a tailored quote.",
                "/images/catalog/serigraphy.webp",
                true
            ),
            (
                "Stenciling Printing Services",
                "Packaging Printing",
                "Precision stencil ink application for markings, packaging and specialty fabrics.",
                "Precision stencil ink application for markings, packaging and specialty fabrics. Share your material, quantity and artwork requirements for a tailored quote.",
                "/images/catalog/non-woven-bags.jpg",
                false
            ),
            (
                "Custom Screen Printing",
                "Packaging Printing",
                "Bespoke printing adapted to client materials, sizes and colour palettes.",
                "Bespoke printing adapted to client materials, sizes and colour palettes. Share your material, quantity and artwork requirements for a tailored quote.",
                "/images/catalog/non-woven-bags.jpg",
                false
            )
        };

        foreach (var def in serviceDefinitions)
        {
            var slug = Slug(def.Title);
            var item = await db.ServiceItems.FirstOrDefaultAsync(s => s.Slug == slug || s.Title == def.Title);
            if (!categories.TryGetValue(def.CatName, out var catObj))
            {
                catObj = await db.ServiceCategories.FirstAsync(c => c.Name == def.CatName);
            }

            if (item == null)
            {
                db.ServiceItems.Add(new ServiceItem
                {
                    Title = def.Title,
                    Slug = slug,
                    ShortDescription = def.Short,
                    FullDescription = def.Full,
                    ImagePath = def.Image,
                    CategoryId = catObj.Id,
                    IsFeatured = def.Featured,
                    PricingType = "Request for Price"
                });
            }
        }
        await db.SaveChangesAsync();

        var legacyCategoryNames = new[]
        {
            "Apparel Printing",
            "Packaging and Carry Bags",
            "Business Cards & Commercial Stationery",
            "Invitation Cards & Event Stationery",
            "Signage, Flex Banners & LED Glow Boards",
            "Custom Merchandise & Corporate Gifts",
            "Industrial and Specialty"
        };
        var unusedLegacyCategories = await db.ServiceCategories
            .Where(c => legacyCategoryNames.Contains(c.Name) && !c.Services.Any())
            .ToListAsync();
        if (unusedLegacyCategories.Any())
        {
            db.ServiceCategories.RemoveRange(unusedLegacyCategories);
            await db.SaveChangesAsync();
        }

        if (!await db.Faqs.AnyAsync())
        {
            db.Faqs.AddRange(
                new Faq { Question = "Where is Grow Sale Products located?", Answer = businessAddress, DisplayOrder = 1 },
                new Faq { Question = "What are your working hours?", Answer = businessHours, DisplayOrder = 2 },
                new Faq { Question = "How can I get a price estimate for bulk printing?", Answer = $"Submit the enquiry form or call us at {businessPhone} to share your design, quantity and material.", DisplayOrder = 3 },
                new Faq { Question = "Which materials can you print on?", Answer = "Fabric and garments, visiting card stock, invitation boards, carbonless NCR paper, flex banners, LED acrylic boards, mugs & merchandise, non-woven bags, and flat sheets such as acrylic, PVC and metal.", DisplayOrder = 4 });
            await db.SaveChangesAsync();
        }

        var allServices = await db.ServiceItems.ToListAsync();
        ServiceItem GetService(string keyword) =>
            allServices.FirstOrDefault(s => s.Title.Contains(keyword, StringComparison.OrdinalIgnoreCase)) ?? allServices.First();

        var portfolioDefinitions = new (string Title, string Keyword, string Industry, string Material, string Image)[]
        {
            ("Luxury Matte & Gold Foil Visiting Cards", "Visiting", "Corporate & Executive Branding", "400 GSM Velvet Cardstock & Gold Foil", "/images/catalog/visitingcard.jpg"),
            ("Royal Laser-Cut Wedding & Event Invitations", "Invitation", "Luxury Events & Weddings", "Imported Shimmer Board & Gold Serigraphy", "/images/catalog/invitation.jpg"),
            ("GST Triplicate Carbonless NCR Bill Books", "Bill", "Commercial & Retail Accounts", "Carbonless NCR Paper & Hardbound Binding", "/images/catalog/billbook.jpg"),
            ("Outdoor Star Flex Banner & 3D Backlit LED Glow Sign", "Flex", "Retail Storefronts & Signage", "Heavy Frontlit Flex & LED Backlit Acrylic Box", "/images/catalog/banner.avif"),
            ("Custom Corporate Branded Mugs, Bottles & Gift Merch", "Merchandise", "Corporate Gifting & Promotions", "Ceramic, Stainless Steel & Fabric", "/images/catalog/merchandise.webp"),
            ("Custom Cotton T-Shirt Screen Printing", "Apparel", "Apparel & Fashion Brands", "100% Bio-Washed Cotton", "/images/catalog/tshirtprint.jpg"),
            ("Non-Woven Shopping & Packaging Bags", "Stenciling", "Retail & Packaging", "Non-Woven Fabric & Poly", "/images/catalog/non-woven-bags.jpg"),
            ("Corporate Staff Uniforms & Aprons", "Garment", "Hospitality & Corporate", "Heavy Cotton & Polycotton", "/images/catalog/uniform.jpg"),
            ("High-Precision Acrylic Signage", "Flatbed", "Industrial & Signage", "Cast Acrylic & Rigid Sheets", "/images/catalog/flatbed-uv-acrylic.jpg"),
            ("Bespoke Serigraphy & Metallic Foil Cards", "Serigraphy", "Luxury Stationery & Events", "Textured Handmade Board", "/images/catalog/serigraphy.webp"),
            ("Waterproof Vinyl Decals & Industrial Stickers", "Silk", "Manufacturing & Branding", "Gloss PVC Vinyl", "/images/catalog/waterproof-vinyl-decals.webp")
        };

        foreach (var p in portfolioDefinitions)
        {
            var work = await db.PortfolioWorks.FirstOrDefaultAsync(w => w.ProjectTitle == p.Title);
            var service = GetService(p.Keyword);
            if (work == null)
            {
                db.PortfolioWorks.Add(new PortfolioWork
                {
                    ProjectTitle = p.Title,
                    ServiceItemId = service.Id,
                    ClientIndustry = p.Industry,
                    MaterialType = p.Material,
                    ImagePath = p.Image,
                    CompletionDate = DateTime.Now.AddDays(-10)
                });
            }
        }
        await db.SaveChangesAsync();

        var generatedTestimonials = await db.Testimonials.Where(testimonial =>
            (testimonial.CustomerName == "Ramesh Patel" &&
             testimonial.Company == "Patel Textiles" &&
             testimonial.Message == "Grow Sale Products delivers exceptional screen printing quality with sharp colors and timely turnaround for all our bulk orders." &&
             testimonial.Rating == 5) ||
            (testimonial.CustomerName == "Bhavik Shah" &&
             testimonial.Company == "Apex Garments" &&
             testimonial.Message == "Reliable, experienced printing partners in Ahmedabad. Their precision on dark cotton fabrics and carry bags is top notch." &&
             testimonial.Rating == 5))
            .ToListAsync();
        if (generatedTestimonials.Count > 0)
        {
            db.Testimonials.RemoveRange(generatedTestimonials);
            await db.SaveChangesAsync();
        }

        await DesignStudioSeeder.SeedAsync(db, services.GetRequiredService<IWebHostEnvironment>());
    }

    // Creates the accounts listed under DefaultUsers in appsettings.json. Each password is applied
    // once per database, so changing it later on the Profile page is not undone at the next start.
    // Statuses used to be set by hand, so older enquiries may not match their quotations and orders.
    private static async Task CorrectEnquiryStatusesAsync(ApplicationDbContext db)
    {
        var quotations = await db.Quotations.AsNoTracking().Include(x => x.Order).Where(x => x.EnquiryId != null).ToListAsync();
        foreach (var enquiry in await db.Enquiries.ToListAsync())
        {
            var status = EnquiryStatuses.Derive(enquiry.Status, quotations.Where(x => x.EnquiryId == enquiry.Id).ToList());
            if (status == enquiry.Status) continue;
            db.AuditLogs.Add(new AuditLog { UserName = "System", Action = "Corrected enquiry status", EntityType = nameof(Enquiry), EntityId = enquiry.Id.ToString(), Details = $"{enquiry.Status} to {status}" });
            enquiry.Status = status;
        }
        await db.SaveChangesAsync();
    }

    private static async Task SeedDefaultUsersAsync(ApplicationDbContext db, UserManager<IdentityUser> users, IConfiguration configuration, ILogger logger)
    {
        const string marker = "Set default user password";
        foreach (var entry in configuration.GetSection("DefaultUsers").GetChildren())
        {
            var email = entry["Email"]?.Trim();
            var password = entry["Password"];
            var role = entry["Role"];
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password) || !AppRoles.All.Contains(role)) continue;

            var alreadySet = await db.AuditLogs.AnyAsync(x => x.Action == marker && x.EntityId == email);
            var user = await users.FindByEmailAsync(email);
            var result = IdentityResult.Success;
            if (user is null)
            {
                user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
                result = await users.CreateAsync(user, password);
            }
            else if (!alreadySet)
            {
                var token = await users.GeneratePasswordResetTokenAsync(user);
                result = await users.ResetPasswordAsync(user, token, password);
            }

            if (!result.Succeeded)
            {
                logger.LogError("Could not set up default user {Email}: {Errors}", email, string.Join(" ", result.Errors.Select(error => error.Description)));
                continue;
            }

            if (!await users.IsInRoleAsync(user, role!)) await users.AddToRoleAsync(user, role!);
            if (!await db.UserProfiles.AnyAsync(x => x.UserId == user.Id))
                db.UserProfiles.Add(new UserProfile { UserId = user.Id, FullName = entry["FullName"] ?? email });
            if (!alreadySet)
            {
                db.AuditLogs.Add(new AuditLog { UserName = "System", Action = marker, EntityType = "User", EntityId = email });
                logger.LogInformation("Default user {Email} is ready.", email);
            }
            await db.SaveChangesAsync();
        }
    }

    private static string Slug(string text) => string.Join("-", text.ToLowerInvariant().Split(new[] { ' ', '&', ',', '/' }, StringSplitOptions.RemoveEmptyEntries));
}
