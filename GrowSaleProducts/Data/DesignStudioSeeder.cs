using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using GrowSaleProducts.Models;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Data;

// Starting content for Design Studio and the Express Printing settings. It runs only while the tables
// are empty, so an admin's later edits and deletions are never undone. Each template is described once
// here and turned into both the editable design and its gallery preview image.
public static class DesignStudioSeeder
{
    private abstract record Part;
    private record TextPart(string Text, double X, double Y, double Width, double Size, string Color, string Font = "Poppins", bool Bold = false, bool Italic = false, string Align = "left") : Part;
    private record RectPart(double X, double Y, double Width, double Height, string Fill, double Radius = 0) : Part;
    private record CirclePart(double X, double Y, double Radius, string Fill) : Part;

    private record Side(string Background, Part[] Parts);
    private record Seed(string Category, string Slug, string Name, string Description, decimal Width, decimal Height, string Unit, string Options, Side Front, Side? Back = null);

    private const string Ink = "#161616";
    private const string Magenta = "#C8281C";
    private const string Cyan = "#1A4E9E";
    private const string Gold = "#F5B700";
    private const string Paper = "#FFFDF6";
    private const string Cream = "#F4ECDC";
    private const string TextImagesColours = "Text, Images, Colours";

    public static async Task SeedAsync(ApplicationDbContext db, IWebHostEnvironment environment)
    {
        await SeedExpressSettingsAsync(db);

        var categoryDefinitions = new (string Name, string Slug, string Icon, string Mockup, string Profile, bool HasBack, string ServiceCategory, string Description)[]
        {
            ("T-Shirt Printing", "t-shirt-printing", "bi-person-standing-dress", "tshirt", "screen", false, "Screen Printing", "Graphics and slogans for cotton tees, team wear and events."),
            ("Business Cards", "business-cards", "bi-person-vcard", "card", "digital", true, "Digital Printing", "Front and back visiting cards for professionals."),
            ("Wedding Invitations", "wedding-invitations", "bi-heart", "invitation", "digital", true, "Digital Printing", "Elegant cards for your wedding and ceremonies."),
            ("Birthday Invitations", "birthday-invitations", "bi-balloon", "invitation", "digital", false, "Digital Printing", "Cheerful invitations for birthdays of every age."),
            ("Flex Banners", "flex-banners", "bi-signpost-split", "banner", "largeformat", false, "Large Format & Signage Printing", "Shop hoardings and event banners that read from far away."),
            ("Promotional Posters", "promotional-posters", "bi-megaphone", "poster", "poster", false, "Digital Printing", "Eye-catching posters for offers and events."),
            ("Mugs", "mugs", "bi-cup-hot", "mug", "sublimation", false, "Sublimation Printing", "Wrap-around designs for ceramic mugs."),
            ("Corporate Gifts", "corporate-gifts", "bi-gift", "gift", "sublimation", false, "Sublimation Printing", "Branded totes and gifts for clients and staff."),
            ("Product Packaging", "product-packaging", "bi-box-seam", "box", "packaging", false, "Packaging Printing", "Boxes and panels that make your product stand out."),
            ("Stickers and Labels", "stickers-and-labels", "bi-tag", "sticker", "packaging", false, "Packaging Printing", "Product labels and round stickers.")
        };

        if (!await db.DesignCategories.AnyAsync())
        {
            var serviceCategories = await db.ServiceCategories.AsNoTracking().ToListAsync();
            var order = 0;
            foreach (var definition in categoryDefinitions)
            {
                db.DesignCategories.Add(new DesignCategory
                {
                    Name = definition.Name,
                    Slug = definition.Slug,
                    Icon = definition.Icon,
                    MockupType = definition.Mockup,
                    PrintProfileKey = definition.Profile,
                    HasBackSide = definition.HasBack,
                    Description = definition.Description,
                    DisplayOrder = ++order,
                    ServiceCategoryId = serviceCategories.FirstOrDefault(x => x.Name == definition.ServiceCategory)?.Id
                });
            }
            await db.SaveChangesAsync();
        }

        var seeds = Templates();
        var previewDirectory = Directory.CreateDirectory(Path.Combine(environment.WebRootPath, "images", "templates")).FullName;
        foreach (var seed in seeds)
        {
            var previewFile = Path.Combine(previewDirectory, $"{seed.Slug}.svg");
            if (!File.Exists(previewFile))
                await File.WriteAllTextAsync(previewFile, BuildSvg(seed), Encoding.UTF8);
        }

        if (!await db.DesignTemplates.AnyAsync())
        {
            var categories = await db.DesignCategories.ToDictionaryAsync(x => x.Slug);
            var created = DateTime.Now;
            foreach (var seed in seeds)
            {
                if (!categories.TryGetValue(seed.Category, out var category)) continue;
                db.DesignTemplates.Add(new DesignTemplate
                {
                    Name = seed.Name,
                    Description = seed.Description,
                    DesignCategoryId = category.Id,
                    PreviewImagePath = $"/images/templates/{seed.Slug}.svg",
                    DesignJson = BuildDesignJson(seed),
                    CanvasWidth = seed.Width,
                    CanvasHeight = seed.Height,
                    Unit = seed.Unit,
                    CustomizationOptions = seed.Options,
                    CreatedAt = created,
                    UpdatedAt = created
                });
            }
            await db.SaveChangesAsync();
        }
    }

    private static async Task SeedExpressSettingsAsync(ApplicationDbContext db)
    {
        if (await db.ExpressPrintingSettings.AnyAsync()) return;
        // Starting values only. Every figure can be changed on the Express Printing settings page.
        db.ExpressPrintingSettings.AddRange(
            new ExpressPrintingSetting
            {
                PriorityType = PrintPriorities.Express,
                IsEnabled = true,
                ChargePercent = 15,
                EstimatedProcessingDays = 3,
                MinimumLeadDays = 2,
                Description = "Priority handling with a shorter estimated completion time."
            },
            new ExpressPrintingSetting
            {
                PriorityType = PrintPriorities.SuperExpress,
                IsEnabled = true,
                ChargePercent = 25,
                EstimatedProcessingDays = 1,
                MinimumLeadDays = 1,
                Description = "Highest production priority, subject to availability and admin approval."
            });
        await db.SaveChangesAsync();
    }

    private static Seed[] Templates()
    {
        // Canvas units: the long side of every design is 1200.
        return
        [
            new("t-shirt-printing", "tee-bold-statement", "Bold Statement Tee", "A big two-line slogan that reads from across the room.", 30, 40, DesignUnits.Centimetres, TextImagesColours,
                new Side(Paper, [
                    new RectPart(60, 380, 780, 16, Magenta),
                    new TextPart("MAKE\nYOUR MARK", 60, 420, 780, 130, Ink, "Oswald", true, Align: "center"),
                    new RectPart(60, 770, 780, 16, Cyan),
                    new TextPart("EST. 2026", 60, 800, 780, 44, Ink, "Montserrat", Align: "center")
                ])),
            new("t-shirt-printing", "tee-team-event", "Team Event Tee", "A round badge with your team name and year.", 30, 40, DesignUnits.Centimetres, TextImagesColours,
                new Side(Paper, [
                    new CirclePart(450, 520, 320, Cyan),
                    new CirclePart(450, 520, 270, Paper),
                    new TextPart("TEAM NAME", 150, 420, 600, 84, Ink, "Oswald", true, Align: "center"),
                    new TextPart("Annual Sports Day", 150, 530, 600, 40, Magenta, "Poppins", Align: "center"),
                    new TextPart("2026", 150, 590, 600, 60, Ink, "Oswald", true, Align: "center")
                ])),

            new("business-cards", "card-modern-magenta", "Modern Red Card", "A clean card with a bold colour band and matching back.", 90, 54, DesignUnits.Millimetres, "Text, Logo, Colours, Front and back",
                new Side(Paper, [
                    new RectPart(0, 0, 340, 720, Magenta),
                    new TextPart("YOUR\nLOGO", 30, 290, 280, 58, Paper, "Montserrat", true, Align: "center"),
                    new TextPart("Your Name", 400, 170, 760, 76, Ink, "Poppins", true),
                    new TextPart("Job Title", 400, 265, 760, 40, Magenta),
                    new TextPart("+91 98765 43210\nname@yourcompany.com\nAhmedabad, Gujarat", 400, 370, 760, 40, Ink)
                ]),
                new Side(Magenta, [
                    new TextPart("YOUR COMPANY", 100, 280, 1000, 88, Paper, "Montserrat", true, Align: "center"),
                    new TextPart("Your tagline goes here", 100, 390, 1000, 40, Paper, Align: "center")
                ])),
            new("business-cards", "card-classic-ink", "Classic Ink Card", "A dark, confident card with a gold accent.", 90, 54, DesignUnits.Millimetres, "Text, Logo, Colours, Front and back",
                new Side(Ink, [
                    new TextPart("Your Name", 90, 200, 1000, 86, Paper, "Playfair Display", true),
                    new RectPart(90, 320, 170, 8, Gold),
                    new TextPart("Managing Director", 90, 345, 1000, 42, Gold),
                    new TextPart("+91 98765 43210  |  name@yourcompany.com", 90, 490, 1020, 36, Paper)
                ]),
                new Side(Paper, [
                    new CirclePart(600, 260, 120, Ink),
                    new TextPart("YC", 480, 200, 240, 96, Gold, "Playfair Display", true, Align: "center"),
                    new TextPart("YOUR COMPANY", 100, 420, 1000, 60, Ink, "Playfair Display", true, Align: "center"),
                    new TextPart("Ahmedabad, Gujarat", 100, 500, 1000, 36, Ink, Align: "center")
                ])),

            new("wedding-invitations", "wedding-royal-gold", "Royal Gold Wedding", "A traditional invitation with gold details and a printed back.", 148, 210, DesignUnits.Millimetres, "Text, Images, Colours, Front and back",
                new Side(Cream, [
                    new RectPart(40, 40, 776, 16, Gold),
                    new RectPart(40, 1144, 776, 16, Gold),
                    new TextPart("Together with their families", 80, 170, 696, 40, Ink, "Playfair Display", Italic: true, Align: "center"),
                    new TextPart("Bride Name", 80, 330, 696, 96, Magenta, "Great Vibes", Align: "center"),
                    new TextPart("&", 80, 450, 696, 72, Gold, "Great Vibes", Align: "center"),
                    new TextPart("Groom Name", 80, 540, 696, 96, Magenta, "Great Vibes", Align: "center"),
                    new TextPart("request the honour of your presence", 80, 700, 696, 34, Ink, "Playfair Display", Align: "center"),
                    new TextPart("Sunday, 14 February 2027\n7:00 PM\nGrand Hall, Ahmedabad", 80, 790, 696, 40, Ink, "Playfair Display", true, Align: "center")
                ]),
                new Side(Gold, [
                    new TextPart("With love and blessings", 80, 520, 696, 72, Paper, "Great Vibes", Align: "center"),
                    new TextPart("Family Names", 80, 620, 696, 40, Paper, "Playfair Display", Align: "center")
                ])),
            new("wedding-invitations", "wedding-floral-pink", "Soft Rose Wedding", "A gentle, modern invitation with rose accents.", 148, 210, DesignUnits.Millimetres, "Text, Images, Colours, Front and back",
                new Side(Paper, [
                    new CirclePart(0, 0, 230, "#F8BBD0"),
                    new CirclePart(846, 1200, 230, "#F8BBD0"),
                    new TextPart("Save the Date", 80, 240, 696, 92, Magenta, "Lobster", Align: "center"),
                    new TextPart("Bride & Groom", 80, 450, 696, 76, Ink, "Playfair Display", true, Align: "center"),
                    new RectPart(330, 570, 186, 6, Magenta),
                    new TextPart("14 February 2027", 80, 620, 696, 48, Ink, "Montserrat", Align: "center"),
                    new TextPart("Ahmedabad, Gujarat", 80, 690, 696, 38, Ink, "Montserrat", Align: "center")
                ]),
                new Side("#F8BBD0", [
                    new TextPart("We can't wait to celebrate with you", 80, 540, 696, 56, Ink, "Playfair Display", Italic: true, Align: "center")
                ])),

            new("birthday-invitations", "birthday-balloons", "Colourful Balloons", "Bright balloons for a children's birthday party.", 150, 150, DesignUnits.Millimetres, TextImagesColours,
                new Side("#E0F2FE", [
                    new CirclePart(190, 200, 110, Magenta),
                    new CirclePart(1010, 200, 110, Gold),
                    new CirclePart(600, 150, 90, Cyan),
                    new TextPart("You're Invited!", 100, 380, 1000, 120, Magenta, "Lobster", Align: "center"),
                    new TextPart("Name is turning 6", 100, 560, 1000, 72, Ink, "Poppins", true, Align: "center"),
                    new TextPart("Saturday, 12 June, 4:00 PM\nYour address here", 100, 740, 1000, 52, Ink, Align: "center")
                ])),
            new("birthday-invitations", "birthday-elegant-night", "Elegant Night", "A dark, stylish invitation for a grown-up celebration.", 150, 150, DesignUnits.Millimetres, TextImagesColours,
                new Side(Ink, [
                    new RectPart(60, 60, 1080, 8, Gold),
                    new RectPart(60, 1132, 1080, 8, Gold),
                    new TextPart("Let's celebrate", 100, 250, 1000, 96, Gold, "Great Vibes", Align: "center"),
                    new TextPart("NAME'S 40TH", 100, 420, 1000, 120, Paper, "Oswald", true, Align: "center"),
                    new TextPart("Saturday, 12 June, 8:00 PM\nYour venue here", 100, 700, 1000, 52, Paper, "Montserrat", Align: "center")
                ])),

            new("flex-banners", "banner-grand-opening", "Grand Opening Banner", "A loud banner for a new shop opening.", 72, 36, DesignUnits.Inches, TextImagesColours,
                new Side(Magenta, [
                    new RectPart(0, 470, 1200, 130, Ink),
                    new TextPart("GRAND OPENING", 60, 90, 1080, 130, Paper, "Oswald", true, Align: "center"),
                    new TextPart("Your Shop Name", 60, 270, 1080, 86, Gold, "Poppins", true, Align: "center"),
                    new TextPart("Sunday 10 AM onwards  |  +91 98765 43210", 60, 505, 1080, 46, Paper, Align: "center")
                ])),
            new("flex-banners", "banner-big-sale", "Big Sale Banner", "Shout about your sale from across the road.", 72, 36, DesignUnits.Inches, TextImagesColours,
                new Side(Gold, [
                    new CirclePart(980, 290, 190, Magenta),
                    new TextPart("50%\nOFF", 800, 180, 360, 90, Paper, "Oswald", true, Align: "center"),
                    new TextPart("BIG SALE", 60, 120, 720, 170, Ink, "Oswald", true),
                    new TextPart("On everything in store, this week only", 60, 340, 720, 44, Ink, "Poppins", true),
                    new TextPart("Your Shop Name, Ahmedabad", 60, 460, 720, 40, Ink)
                ])),

            new("promotional-posters", "poster-event", "Event Poster", "A bold poster for concerts, seminars and fairs.", 297, 420, DesignUnits.Millimetres, TextImagesColours,
                new Side(Ink, [
                    new CirclePart(700, 240, 330, Magenta),
                    new TextPart("LIVE\nEVENT", 70, 280, 720, 170, Paper, "Oswald", true),
                    new RectPart(70, 720, 180, 12, Gold),
                    new TextPart("Saturday, 12 June, 7:00 PM", 70, 770, 720, 50, Paper, "Poppins", true),
                    new TextPart("Town Hall, Ahmedabad\nTickets from ₹499", 70, 850, 720, 44, Paper)
                ])),
            new("promotional-posters", "poster-offer", "Special Offer Poster", "A clean poster that puts your offer first.", 297, 420, DesignUnits.Millimetres, TextImagesColours,
                new Side(Paper, [
                    new RectPart(0, 0, 849, 460, Cyan),
                    new TextPart("SPECIAL\nOFFER", 60, 110, 729, 130, Paper, "Montserrat", true),
                    new TextPart("Buy one, get one free", 60, 530, 729, 64, Ink, "Poppins", true),
                    new TextPart("Describe your offer here in one or two short lines. Keep it simple.", 60, 640, 729, 40, Ink),
                    new RectPart(60, 930, 729, 130, Magenta, 16),
                    new TextPart("Visit us today", 60, 965, 729, 56, Paper, "Poppins", true, Align: "center")
                ])),

            new("mugs", "mug-worlds-best", "World's Best Mug", "A classic gift, ready for any name or title.", 200, 85, DesignUnits.Millimetres, TextImagesColours,
                new Side(Paper, [
                    new CirclePart(190, 255, 130, Magenta),
                    new TextPart("#1", 90, 195, 200, 110, Paper, "Oswald", true, Align: "center"),
                    new TextPart("World's Best", 390, 130, 780, 96, Ink, "Lobster"),
                    new TextPart("BOSS", 390, 245, 780, 128, Magenta, "Oswald", true)
                ])),
            new("mugs", "mug-company-logo", "Company Mug", "Your brand name wrapped around a clean mug.", 200, 85, DesignUnits.Millimetres, "Text, Logo, Colours",
                new Side(Ink, [
                    new RectPart(0, 410, 1200, 100, Cyan),
                    new TextPart("YOUR COMPANY", 80, 140, 1040, 120, Paper, "Montserrat", true, Align: "center"),
                    new TextPart("Your tagline goes here", 80, 290, 1040, 52, Paper, Align: "center")
                ])),

            new("corporate-gifts", "gift-tote-brand", "Branded Tote", "A simple tote print for events and shops.", 25, 30, DesignUnits.Centimetres, "Text, Logo, Colours",
                new Side(Paper, [
                    new CirclePart(500, 420, 240, Magenta),
                    new TextPart("YOUR\nBRAND", 260, 320, 480, 88, Paper, "Montserrat", true, Align: "center"),
                    new TextPart("Thank you for shopping with us", 80, 760, 840, 50, Ink, "Playfair Display", Italic: true, Align: "center")
                ])),
            new("corporate-gifts", "gift-thank-you", "Thank You Gift Print", "A warm message for clients and staff.", 25, 30, DesignUnits.Centimetres, TextImagesColours,
                new Side(Cream, [
                    new RectPart(70, 70, 860, 10, Gold),
                    new RectPart(70, 1120, 860, 10, Gold),
                    new TextPart("Thank You", 80, 380, 840, 150, Magenta, "Great Vibes", Align: "center"),
                    new TextPart("for being part of our journey", 80, 570, 840, 46, Ink, "Playfair Display", Align: "center"),
                    new TextPart("YOUR COMPANY", 80, 900, 840, 44, Ink, "Montserrat", true, Align: "center")
                ])),

            new("product-packaging", "package-natural", "Natural Product Box", "A soft, earthy panel for food and skincare.", 200, 150, DesignUnits.Millimetres, TextImagesColours,
                new Side("#F2EEE8", [
                    new RectPart(0, 700, 1200, 200, "#3F6212"),
                    new TextPart("Pure & Natural", 90, 170, 1020, 110, "#3F6212", "Playfair Display", true, Align: "center"),
                    new TextPart("PRODUCT NAME", 90, 340, 1020, 76, Ink, "Montserrat", true, Align: "center"),
                    new TextPart("Net weight 250 g", 90, 460, 1020, 42, Ink, Align: "center"),
                    new TextPart("Your Company, Ahmedabad", 90, 770, 1020, 46, Paper, Align: "center")
                ])),
            new("product-packaging", "package-bold", "Bold Retail Box", "A strong panel that stands out on a shelf.", 200, 150, DesignUnits.Millimetres, TextImagesColours,
                new Side(Ink, [
                    new RectPart(0, 0, 90, 900, Magenta),
                    new TextPart("PRODUCT\nNAME", 170, 180, 960, 150, Paper, "Oswald", true),
                    new TextPart("New and improved", 170, 560, 960, 60, Gold, "Poppins", true),
                    new TextPart("Your Company, Ahmedabad", 170, 740, 960, 42, Paper)
                ])),

            new("stickers-and-labels", "sticker-round-seal", "Round Seal Sticker", "A round sticker for packets, jars and boxes.", 50, 50, DesignUnits.Millimetres, TextImagesColours,
                new Side(Paper, [
                    new CirclePart(600, 600, 590, Magenta),
                    new CirclePart(600, 600, 500, Paper),
                    new TextPart("HANDMADE", 150, 410, 900, 110, Magenta, "Oswald", true, Align: "center"),
                    new TextPart("with love", 150, 550, 900, 120, Ink, "Great Vibes", Align: "center"),
                    new TextPart("YOUR BRAND", 150, 720, 900, 60, Ink, "Montserrat", true, Align: "center")
                ])),
            new("stickers-and-labels", "label-product", "Product Label", "A tidy label with room for your product details.", 100, 60, DesignUnits.Millimetres, TextImagesColours,
                new Side(Paper, [
                    new RectPart(0, 0, 1200, 170, Cyan),
                    new TextPart("YOUR BRAND", 60, 45, 1080, 80, Paper, "Montserrat", true, Align: "center"),
                    new TextPart("Product Name", 60, 240, 1080, 96, Ink, "Poppins", true, Align: "center"),
                    new TextPart("Net quantity 500 ml  |  MRP ₹199", 60, 390, 1080, 48, Ink, Align: "center"),
                    new TextPart("Made in India", 60, 500, 1080, 44, Magenta, Align: "center")
                ]))
        ];
    }

    private static (double Width, double Height) LogicalSize(Seed seed)
    {
        var scale = 1200 / (double)Math.Max(seed.Width, seed.Height);
        return (Math.Round((double)seed.Width * scale), Math.Round((double)seed.Height * scale));
    }

    private static string BuildDesignJson(Seed seed)
    {
        var size = LogicalSize(seed);
        return JsonSerializer.Serialize(new
        {
            version = 1,
            width = size.Width,
            height = size.Height,
            front = SideJson(seed.Front),
            back = seed.Back is null ? null : SideJson(seed.Back)
        }, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    private static object SideJson(Side side) => new
    {
        version = "5.3.0",
        background = side.Background,
        objects = side.Parts.Select((part, index) => PartJson(part, index)).ToArray()
    };

    private static object PartJson(Part part, int index) => part switch
    {
        TextPart text => new Dictionary<string, object>
        {
            ["type"] = "textbox",
            ["version"] = "5.3.0",
            ["layerName"] = text.Text.Split('\n')[0],
            ["left"] = text.X,
            ["top"] = text.Y,
            ["width"] = text.Width,
            ["text"] = text.Text,
            ["fontSize"] = text.Size,
            ["fontFamily"] = text.Font,
            ["fontWeight"] = text.Bold ? "bold" : "normal",
            ["fontStyle"] = text.Italic ? "italic" : "normal",
            ["textAlign"] = text.Align,
            ["fill"] = text.Color,
            // Fabric.js expects this list on every text object, even when it is empty.
            ["styles"] = Array.Empty<object>()
        },
        RectPart rect => new Dictionary<string, object>
        {
            ["type"] = "rect",
            ["version"] = "5.3.0",
            ["layerName"] = $"Shape {index + 1}",
            ["left"] = rect.X,
            ["top"] = rect.Y,
            ["width"] = rect.Width,
            ["height"] = rect.Height,
            ["rx"] = rect.Radius,
            ["ry"] = rect.Radius,
            ["fill"] = rect.Fill
        },
        CirclePart circle => new Dictionary<string, object>
        {
            ["type"] = "circle",
            ["version"] = "5.3.0",
            ["layerName"] = $"Circle {index + 1}",
            ["left"] = circle.X - circle.Radius,
            ["top"] = circle.Y - circle.Radius,
            ["radius"] = circle.Radius,
            ["fill"] = circle.Fill
        },
        _ => throw new InvalidOperationException("Unknown template part.")
    };

    // The gallery image. Only the front is shown; the fonts fall back gently when an image cannot load web fonts.
    private static string BuildSvg(Seed seed)
    {
        var (width, height) = LogicalSize(seed);
        var svg = new StringBuilder();
        svg.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {width} {height}\" width=\"{width}\" height=\"{height}\">");
        svg.Append($"<rect width=\"{width}\" height=\"{height}\" fill=\"{seed.Front.Background}\"/>");
        foreach (var part in seed.Front.Parts)
        {
            switch (part)
            {
                case RectPart rect:
                    svg.Append($"<rect x=\"{rect.X}\" y=\"{rect.Y}\" width=\"{rect.Width}\" height=\"{rect.Height}\" rx=\"{rect.Radius}\" fill=\"{rect.Fill}\"/>");
                    break;
                case CirclePart circle:
                    svg.Append($"<circle cx=\"{circle.X}\" cy=\"{circle.Y}\" r=\"{circle.Radius}\" fill=\"{circle.Fill}\"/>");
                    break;
                case TextPart text:
                    var anchor = text.Align switch { "center" => "middle", "right" => "end", _ => "start" };
                    var x = text.Align switch { "center" => text.X + text.Width / 2, "right" => text.X + text.Width, _ => text.X };
                    var family = text.Font switch
                    {
                        "Great Vibes" or "Lobster" => "'Segoe Script', 'Brush Script MT', cursive",
                        "Playfair Display" or "Merriweather" => "Georgia, 'Times New Roman', serif",
                        "Oswald" => "Impact, 'Arial Narrow', sans-serif",
                        _ => "'Segoe UI', Arial, sans-serif"
                    };
                    var lines = text.Text.Split('\n');
                    for (var i = 0; i < lines.Length; i++)
                    {
                        var baseline = text.Y + text.Size * 0.9 + i * text.Size * 1.16;
                        svg.Append($"<text x=\"{x}\" y=\"{baseline}\" font-family=\"{family}\" font-size=\"{text.Size}\" text-anchor=\"{anchor}\" fill=\"{text.Color}\"{(text.Bold ? " font-weight=\"700\"" : "")}{(text.Italic ? " font-style=\"italic\"" : "")}>{System.Net.WebUtility.HtmlEncode(lines[i])}</text>");
                    }
                    break;
            }
        }
        svg.Append("</svg>");
        return svg.ToString();
    }
}
