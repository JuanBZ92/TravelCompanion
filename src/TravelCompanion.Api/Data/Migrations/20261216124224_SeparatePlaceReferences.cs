using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TravelCompanion.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class SeparatePlaceReferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s'; SET LOCAL statement_timeout = '60s';");

            migrationBuilder.AddColumn<string>("CuratedNotes", "Reservations", type: "text", nullable: true);
            migrationBuilder.AddColumn<string>("CuratedNotesEn", "Reservations", type: "text", nullable: true);

            migrationBuilder.DropForeignKey(
                name: "FK_NotificationOutboxItems_Recommendations_RecommendationId",
                table: "NotificationOutboxItems");

            migrationBuilder.DropForeignKey(
                name: "FK_RecommendationInteractionSignals_Recommendations_Recommenda~",
                table: "RecommendationInteractionSignals");

            migrationBuilder.DropForeignKey(
                name: "FK_Reservations_Recommendations_RecommendationId",
                table: "Reservations");

            migrationBuilder.DropForeignKey(
                name: "FK_ThematicRouteStops_Recommendations_RecommendationId",
                table: "ThematicRouteStops");

            migrationBuilder.DropForeignKey(
                name: "FK_TravelAssistantFeedbackItems_Recommendations_Recommendation~",
                table: "TravelAssistantFeedbackItems");

            migrationBuilder.DropTable(
                name: "RecommendationTravelPackages");

            migrationBuilder.DropTable(
                name: "YukuCatalogPlaceVersions");

            migrationBuilder.DropTable(
                name: "YukuCatalogVersions");

            migrationBuilder.DropTable(
                name: "Recommendations");

            migrationBuilder.DropIndex(
                name: "IX_ThematicRouteStops_RecommendationId",
                table: "ThematicRouteStops");

            migrationBuilder.DropIndex(
                name: "IX_Reservations_RecommendationId",
                table: "Reservations");

            migrationBuilder.DropIndex(
                name: "IX_NotificationOutboxItems_RecommendationId",
                table: "NotificationOutboxItems");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s'; SET LOCAL statement_timeout = '60s';");

            migrationBuilder.DropColumn("CuratedNotes", "Reservations");
            migrationBuilder.DropColumn("CuratedNotesEn", "Reservations");

            migrationBuilder.CreateTable(
                name: "Recommendations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DestinationId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccessLevel = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Category = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    CitySlug = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    CurationNotes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Description = table.Column<string>(type: "text", nullable: false),
                    DescriptionEn = table.Column<string>(type: "text", nullable: true),
                    EditorialReviewedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ExternalId = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    ExtraDescription = table.Column<string>(type: "text", nullable: true),
                    ExtraDescriptionEn = table.Column<string>(type: "text", nullable: true),
                    IsCatalogArchived = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    IsFreePreview = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    IsPriceKnown = table.Column<bool>(type: "boolean", nullable: false),
                    Latitude = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: false),
                    Longitude = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: false),
                    ManagedByYukuCatalog = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    Neighborhood = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    OpeningHours = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    OriginalPrice = table.Column<string>(type: "text", nullable: true),
                    PriceLevel = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ProviderPlaceId = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    Rating = table.Column<double>(type: "double precision", nullable: true),
                    RefinedType = table.Column<string>(type: "text", nullable: true),
                    RefinedTypeEn = table.Column<string>(type: "text", nullable: true),
                    ReservationInstructions = table.Column<string>(type: "text", nullable: true),
                    ReservationInstructionsEn = table.Column<string>(type: "text", nullable: true),
                    ReservationSource = table.Column<string>(type: "text", nullable: true),
                    SourceName = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    SourceUrl = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    SuggestedDurationMinutes = table.Column<int>(type: "integer", nullable: false),
                    Tags = table.Column<List<string>>(type: "text[]", nullable: false),
                    Title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    VerificationConfidence = table.Column<int>(type: "integer", nullable: true),
                    VerificationNotes = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Recommendations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Recommendations_Destinations_DestinationId",
                        column: x => x.DestinationId,
                        principalTable: "Destinations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "YukuCatalogPlaceVersions",
                columns: table => new
                {
                    DestinationId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlaceId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    IsRemoved = table.Column<bool>(type: "boolean", nullable: false),
                    SourceUpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_YukuCatalogPlaceVersions", x => new { x.DestinationId, x.PlaceId });
                    table.ForeignKey(
                        name: "FK_YukuCatalogPlaceVersions_Destinations_DestinationId",
                        column: x => x.DestinationId,
                        principalTable: "Destinations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "YukuCatalogVersions",
                columns: table => new
                {
                    DestinationId = table.Column<Guid>(type: "uuid", nullable: false),
                    ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SourceUpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_YukuCatalogVersions", x => x.DestinationId);
                    table.ForeignKey(
                        name: "FK_YukuCatalogVersions_Destinations_DestinationId",
                        column: x => x.DestinationId,
                        principalTable: "Destinations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RecommendationTravelPackages",
                columns: table => new
                {
                    RecommendationId = table.Column<Guid>(type: "uuid", nullable: false),
                    TravelPackageId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecommendationTravelPackages", x => new { x.RecommendationId, x.TravelPackageId });
                    table.ForeignKey(
                        name: "FK_RecommendationTravelPackages_Recommendations_Recommendation~",
                        column: x => x.RecommendationId,
                        principalTable: "Recommendations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RecommendationTravelPackages_TravelPackages_TravelPackageId",
                        column: x => x.TravelPackageId,
                        principalTable: "TravelPackages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ThematicRouteStops_RecommendationId",
                table: "ThematicRouteStops",
                column: "RecommendationId");

            migrationBuilder.CreateIndex(
                name: "IX_Reservations_RecommendationId",
                table: "Reservations",
                column: "RecommendationId");

            migrationBuilder.CreateIndex(
                name: "IX_NotificationOutboxItems_RecommendationId",
                table: "NotificationOutboxItems",
                column: "RecommendationId");

            migrationBuilder.CreateIndex(
                name: "IX_Recommendations_DestinationId_Category_Title",
                table: "Recommendations",
                columns: new[] { "DestinationId", "Category", "Title" });

            migrationBuilder.CreateIndex(
                name: "IX_Recommendations_DestinationId_CitySlug",
                table: "Recommendations",
                columns: new[] { "DestinationId", "CitySlug" });

            migrationBuilder.CreateIndex(
                name: "IX_Recommendations_DestinationId_ExternalId",
                table: "Recommendations",
                columns: new[] { "DestinationId", "ExternalId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Recommendations_DestinationId_ProviderPlaceId",
                table: "Recommendations",
                columns: new[] { "DestinationId", "ProviderPlaceId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Recommendations_DestinationId_Title",
                table: "Recommendations",
                columns: new[] { "DestinationId", "Title" });

            migrationBuilder.CreateIndex(
                name: "IX_RecommendationTravelPackages_TravelPackageId",
                table: "RecommendationTravelPackages",
                column: "TravelPackageId");

            // New travel records can point at external places. A rollback must not delete them.
            migrationBuilder.Sql("""
                ALTER TABLE "NotificationOutboxItems" ADD CONSTRAINT "FK_NotificationOutboxItems_Recommendations_RecommendationId" FOREIGN KEY ("RecommendationId")
                    REFERENCES "Recommendations" ("Id") ON DELETE SET NULL NOT VALID;
                ALTER TABLE "RecommendationInteractionSignals" ADD CONSTRAINT "FK_RecommendationInteractionSignals_Recommendations_Recommenda~" FOREIGN KEY ("RecommendationId")
                    REFERENCES "Recommendations" ("Id") ON DELETE CASCADE NOT VALID;
                ALTER TABLE "Reservations" ADD CONSTRAINT "FK_Reservations_Recommendations_RecommendationId" FOREIGN KEY ("RecommendationId")
                    REFERENCES "Recommendations" ("Id") ON DELETE SET NULL NOT VALID;
                ALTER TABLE "ThematicRouteStops" ADD CONSTRAINT "FK_ThematicRouteStops_Recommendations_RecommendationId" FOREIGN KEY ("RecommendationId")
                    REFERENCES "Recommendations" ("Id") ON DELETE RESTRICT NOT VALID;
                ALTER TABLE "TravelAssistantFeedbackItems" ADD CONSTRAINT "FK_TravelAssistantFeedbackItems_Recommendations_Recommendation~" FOREIGN KEY ("RecommendationId")
                    REFERENCES "Recommendations" ("Id") ON DELETE CASCADE NOT VALID;
                CREATE TRIGGER recommendations_mobile_version AFTER INSERT OR UPDATE OR DELETE ON "Recommendations"
                    FOR EACH ROW EXECUTE FUNCTION bump_recommendation_versions();
                CREATE TRIGGER package_memberships_mobile_version AFTER INSERT OR UPDATE OR DELETE ON "RecommendationTravelPackages"
                    FOR EACH ROW EXECUTE FUNCTION bump_package_membership_versions();
                """);
        }
    }
}
