using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GrowSaleProducts.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDesignStudioAndExpressPrinting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ExpressChargePercent",
                table: "Quotations",
                type: "TEXT",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "PriorityType",
                table: "Quotations",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "CompletionDateChangedAt",
                table: "Orders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ConfirmedCompletionDate",
                table: "Orders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ExpressCharge",
                table: "Orders",
                type: "TEXT",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ExpressChargePercent",
                table: "Orders",
                type: "TEXT",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTime>(
                name: "PreviousCompletionDate",
                table: "Orders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RequestedCompletionDate",
                table: "Orders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ConfirmedCompletionDate",
                table: "Enquiries",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CustomerDesignId",
                table: "Enquiries",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExpressAdminNotes",
                table: "Enquiries",
                type: "TEXT",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExpressApprovalStatus",
                table: "Enquiries",
                type: "TEXT",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "ExpressDecidedAt",
                table: "Enquiries",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExpressDecidedBy",
                table: "Enquiries",
                type: "TEXT",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExpressRejectionReason",
                table: "Enquiries",
                type: "TEXT",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PreferredPickupDate",
                table: "Enquiries",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PriorityType",
                table: "Enquiries",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "RequestedCompletionDate",
                table: "Enquiries",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RequiredQuantity",
                table: "Enquiries",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SuggestedCompletionDate",
                table: "Enquiries",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UrgentInstructions",
                table: "Enquiries",
                type: "TEXT",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UrgentReason",
                table: "Enquiries",
                type: "TEXT",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DesignAssets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CustomerUserId = table.Column<string>(type: "TEXT", nullable: false),
                    FileName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    OriginalName = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                    ContentType = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                    FileSize = table.Column<long>(type: "INTEGER", nullable: false),
                    Width = table.Column<int>(type: "INTEGER", nullable: false),
                    Height = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DesignAssets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DesignAssets_AspNetUsers_CustomerUserId",
                        column: x => x.CustomerUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DesignCategories",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    Slug = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                    Icon = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    DisplayOrder = table.Column<int>(type: "INTEGER", nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    MockupType = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    PrintProfileKey = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    HasBackSide = table.Column<bool>(type: "INTEGER", nullable: false),
                    ServiceCategoryId = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DesignCategories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DesignCategories_ServiceCategories_ServiceCategoryId",
                        column: x => x.ServiceCategoryId,
                        principalTable: "ServiceCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "ExpressPrintingSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    PriorityType = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    IsEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    ChargePercent = table.Column<decimal>(type: "TEXT", precision: 5, scale: 2, nullable: false),
                    MinimumOrderAmount = table.Column<decimal>(type: "TEXT", precision: 12, scale: 2, nullable: false),
                    EstimatedProcessingDays = table.Column<int>(type: "INTEGER", nullable: false),
                    MinimumLeadDays = table.Column<int>(type: "INTEGER", nullable: false),
                    MaxActiveOrders = table.Column<int>(type: "INTEGER", nullable: false),
                    AllowSundayCompletion = table.Column<bool>(type: "INTEGER", nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExpressPrintingSettings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DesignTemplates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    DesignCategoryId = table.Column<int>(type: "INTEGER", nullable: false),
                    ServiceItemId = table.Column<int>(type: "INTEGER", nullable: true),
                    PreviewImagePath = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                    DesignJson = table.Column<string>(type: "TEXT", nullable: true),
                    CanvasWidth = table.Column<decimal>(type: "TEXT", precision: 10, scale: 2, nullable: false),
                    CanvasHeight = table.Column<decimal>(type: "TEXT", precision: 10, scale: 2, nullable: false),
                    Unit = table.Column<string>(type: "TEXT", maxLength: 5, nullable: false),
                    CustomizationOptions = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    UseCount = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DesignTemplates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DesignTemplates_DesignCategories_DesignCategoryId",
                        column: x => x.DesignCategoryId,
                        principalTable: "DesignCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DesignTemplates_ServiceItems_ServiceItemId",
                        column: x => x.ServiceItemId,
                        principalTable: "ServiceItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "CustomerDesigns",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CustomerUserId = table.Column<string>(type: "TEXT", nullable: false),
                    TemplateId = table.Column<int>(type: "INTEGER", nullable: true),
                    DesignName = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    CategoryId = table.Column<int>(type: "INTEGER", nullable: true),
                    ProductType = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    CanvasWidth = table.Column<decimal>(type: "TEXT", precision: 10, scale: 2, nullable: false),
                    CanvasHeight = table.Column<decimal>(type: "TEXT", precision: 10, scale: 2, nullable: false),
                    Unit = table.Column<string>(type: "TEXT", maxLength: 5, nullable: false),
                    Orientation = table.Column<string>(type: "TEXT", maxLength: 12, nullable: false),
                    DesignJson = table.Column<string>(type: "TEXT", nullable: true),
                    PreviewImagePath = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    BackPreviewImagePath = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    PrintFilePath = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    BackPrintFilePath = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    ReviewNote = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    ParentDesignId = table.Column<int>(type: "INTEGER", nullable: true),
                    Revision = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerDesigns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CustomerDesigns_AspNetUsers_CustomerUserId",
                        column: x => x.CustomerUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerDesigns_CustomerDesigns_ParentDesignId",
                        column: x => x.ParentDesignId,
                        principalTable: "CustomerDesigns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerDesigns_DesignCategories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "DesignCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_CustomerDesigns_DesignTemplates_TemplateId",
                        column: x => x.TemplateId,
                        principalTable: "DesignTemplates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "DesignAnalyses",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    OwnerUserId = table.Column<string>(type: "TEXT", nullable: false),
                    CustomerDesignId = table.Column<int>(type: "INTEGER", nullable: true),
                    EnquiryId = table.Column<int>(type: "INTEGER", nullable: true),
                    OriginalFileName = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                    StoredFileName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    FileFormat = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                    FileSize = table.Column<long>(type: "INTEGER", nullable: false),
                    ImageWidth = table.Column<int>(type: "INTEGER", nullable: true),
                    ImageHeight = table.Column<int>(type: "INTEGER", nullable: true),
                    PageCount = table.Column<int>(type: "INTEGER", nullable: true),
                    ServiceCategoryId = table.Column<int>(type: "INTEGER", nullable: true),
                    ServiceItemId = table.Column<int>(type: "INTEGER", nullable: true),
                    PrintProfileKey = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    PrintTypeName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    PrintWidth = table.Column<decimal>(type: "TEXT", precision: 10, scale: 2, nullable: false),
                    PrintHeight = table.Column<decimal>(type: "TEXT", precision: 10, scale: 2, nullable: false),
                    Unit = table.Column<string>(type: "TEXT", maxLength: 5, nullable: false),
                    Material = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    Quantity = table.Column<int>(type: "INTEGER", nullable: true),
                    EffectiveDpi = table.Column<double>(type: "REAL", nullable: true),
                    RecommendedDpi = table.Column<int>(type: "INTEGER", nullable: false),
                    MinimumDpi = table.Column<int>(type: "INTEGER", nullable: false),
                    AspectRatio = table.Column<double>(type: "REAL", nullable: true),
                    RequiredAspectRatio = table.Column<double>(type: "REAL", nullable: true),
                    AspectDifferencePercent = table.Column<double>(type: "REAL", nullable: true),
                    SharpnessScore = table.Column<double>(type: "REAL", nullable: true),
                    HasTransparency = table.Column<bool>(type: "INTEGER", nullable: true),
                    AnalysisStatus = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    ChecksJson = table.Column<string>(type: "TEXT", nullable: false),
                    Warnings = table.Column<string>(type: "TEXT", nullable: true),
                    Recommendations = table.Column<string>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DesignAnalyses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DesignAnalyses_AspNetUsers_OwnerUserId",
                        column: x => x.OwnerUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DesignAnalyses_CustomerDesigns_CustomerDesignId",
                        column: x => x.CustomerDesignId,
                        principalTable: "CustomerDesigns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_DesignAnalyses_Enquiries_EnquiryId",
                        column: x => x.EnquiryId,
                        principalTable: "Enquiries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_DesignAnalyses_ServiceCategories_ServiceCategoryId",
                        column: x => x.ServiceCategoryId,
                        principalTable: "ServiceCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_DesignAnalyses_ServiceItems_ServiceItemId",
                        column: x => x.ServiceItemId,
                        principalTable: "ServiceItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Enquiries_CustomerDesignId",
                table: "Enquiries",
                column: "CustomerDesignId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerDesigns_CategoryId",
                table: "CustomerDesigns",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerDesigns_CustomerUserId_Status",
                table: "CustomerDesigns",
                columns: new[] { "CustomerUserId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerDesigns_ParentDesignId",
                table: "CustomerDesigns",
                column: "ParentDesignId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerDesigns_TemplateId",
                table: "CustomerDesigns",
                column: "TemplateId");

            migrationBuilder.CreateIndex(
                name: "IX_DesignAnalyses_CustomerDesignId",
                table: "DesignAnalyses",
                column: "CustomerDesignId");

            migrationBuilder.CreateIndex(
                name: "IX_DesignAnalyses_EnquiryId",
                table: "DesignAnalyses",
                column: "EnquiryId");

            migrationBuilder.CreateIndex(
                name: "IX_DesignAnalyses_OwnerUserId",
                table: "DesignAnalyses",
                column: "OwnerUserId");

            migrationBuilder.CreateIndex(
                name: "IX_DesignAnalyses_ServiceCategoryId",
                table: "DesignAnalyses",
                column: "ServiceCategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_DesignAnalyses_ServiceItemId",
                table: "DesignAnalyses",
                column: "ServiceItemId");

            migrationBuilder.CreateIndex(
                name: "IX_DesignAssets_CustomerUserId",
                table: "DesignAssets",
                column: "CustomerUserId");

            migrationBuilder.CreateIndex(
                name: "IX_DesignCategories_ServiceCategoryId",
                table: "DesignCategories",
                column: "ServiceCategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_DesignCategories_Slug",
                table: "DesignCategories",
                column: "Slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DesignTemplates_DesignCategoryId",
                table: "DesignTemplates",
                column: "DesignCategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_DesignTemplates_ServiceItemId",
                table: "DesignTemplates",
                column: "ServiceItemId");

            migrationBuilder.CreateIndex(
                name: "IX_ExpressPrintingSettings_PriorityType",
                table: "ExpressPrintingSettings",
                column: "PriorityType",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Enquiries_CustomerDesigns_CustomerDesignId",
                table: "Enquiries",
                column: "CustomerDesignId",
                principalTable: "CustomerDesigns",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            // Records from before this feature were all standard jobs, so they say so rather than holding a blank value.
            migrationBuilder.Sql("UPDATE Enquiries SET PriorityType = 'Standard', ExpressApprovalStatus = 'Not Required' WHERE PriorityType = '';");
            migrationBuilder.Sql("UPDATE Quotations SET PriorityType = 'Standard' WHERE PriorityType = '';");

            // Existing data, kept but brought up to date. The old "Urgent" label becomes Express,
            // with no change to any price, and the seeded FAQ no longer mentions WhatsApp.
            migrationBuilder.Sql("UPDATE Orders SET Priority = 'Express' WHERE Priority = 'Urgent';");
            migrationBuilder.Sql("UPDATE Faqs SET Answer = REPLACE(Answer, 'call / WhatsApp at', 'call us at') WHERE Answer LIKE '%call / WhatsApp at%';");
            migrationBuilder.Sql("UPDATE Faqs SET Answer = REPLACE(Answer, 'use the WhatsApp button', 'call us') WHERE Answer LIKE '%use the WhatsApp button%';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Enquiries_CustomerDesigns_CustomerDesignId",
                table: "Enquiries");

            migrationBuilder.DropTable(
                name: "DesignAnalyses");

            migrationBuilder.DropTable(
                name: "DesignAssets");

            migrationBuilder.DropTable(
                name: "ExpressPrintingSettings");

            migrationBuilder.DropTable(
                name: "CustomerDesigns");

            migrationBuilder.DropTable(
                name: "DesignTemplates");

            migrationBuilder.DropTable(
                name: "DesignCategories");

            migrationBuilder.DropIndex(
                name: "IX_Enquiries_CustomerDesignId",
                table: "Enquiries");

            migrationBuilder.DropColumn(
                name: "ExpressChargePercent",
                table: "Quotations");

            migrationBuilder.DropColumn(
                name: "PriorityType",
                table: "Quotations");

            migrationBuilder.DropColumn(
                name: "CompletionDateChangedAt",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ConfirmedCompletionDate",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ExpressCharge",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ExpressChargePercent",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PreviousCompletionDate",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "RequestedCompletionDate",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ConfirmedCompletionDate",
                table: "Enquiries");

            migrationBuilder.DropColumn(
                name: "CustomerDesignId",
                table: "Enquiries");

            migrationBuilder.DropColumn(
                name: "ExpressAdminNotes",
                table: "Enquiries");

            migrationBuilder.DropColumn(
                name: "ExpressApprovalStatus",
                table: "Enquiries");

            migrationBuilder.DropColumn(
                name: "ExpressDecidedAt",
                table: "Enquiries");

            migrationBuilder.DropColumn(
                name: "ExpressDecidedBy",
                table: "Enquiries");

            migrationBuilder.DropColumn(
                name: "ExpressRejectionReason",
                table: "Enquiries");

            migrationBuilder.DropColumn(
                name: "PreferredPickupDate",
                table: "Enquiries");

            migrationBuilder.DropColumn(
                name: "PriorityType",
                table: "Enquiries");

            migrationBuilder.DropColumn(
                name: "RequestedCompletionDate",
                table: "Enquiries");

            migrationBuilder.DropColumn(
                name: "RequiredQuantity",
                table: "Enquiries");

            migrationBuilder.DropColumn(
                name: "SuggestedCompletionDate",
                table: "Enquiries");

            migrationBuilder.DropColumn(
                name: "UrgentInstructions",
                table: "Enquiries");

            migrationBuilder.DropColumn(
                name: "UrgentReason",
                table: "Enquiries");
        }
    }
}
