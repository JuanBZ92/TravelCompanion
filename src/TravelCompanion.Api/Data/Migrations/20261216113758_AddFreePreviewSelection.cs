using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TravelCompanion.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddFreePreviewSelection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s'; SET LOCAL statement_timeout = '60s';");
            migrationBuilder.AddColumn<bool>(
                name: "IsRemoved",
                table: "YukuCatalogPlaceVersions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Previously withdrawn items were recorded with the fingerprint of JSON null.
            migrationBuilder.Sql("""
                UPDATE "YukuCatalogPlaceVersions" SET "IsRemoved" = TRUE
                WHERE "ContentHash" = upper(encode(sha256(convert_to('null', 'UTF8')), 'hex'));
                """);

            migrationBuilder.AddColumn<bool>(
                name: "IsFreePreview",
                table: "Recommendations",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s'; SET LOCAL statement_timeout = '60s';");
            migrationBuilder.DropColumn(
                name: "IsRemoved",
                table: "YukuCatalogPlaceVersions");

            migrationBuilder.DropColumn(
                name: "IsFreePreview",
                table: "Recommendations");
        }
    }
}
