using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TravelCompanion.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddMobileFeatureSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MobileFeatureSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    PlanNow = table.Column<bool>(type: "boolean", nullable: false),
                    Calendar = table.Column<bool>(type: "boolean", nullable: false),
                    ShareItinerary = table.Column<bool>(type: "boolean", nullable: false),
                    Tomorrow = table.Column<bool>(type: "boolean", nullable: false),
                    JournalPdf = table.Column<bool>(type: "boolean", nullable: false),
                    ExpensesCsv = table.Column<bool>(type: "boolean", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MobileFeatureSettings", x => x.Id);
                    table.CheckConstraint("CK_MobileFeatureSettings_Singleton", "\"Id\" = 1");
                });

            migrationBuilder.InsertData(
                table: "MobileFeatureSettings",
                columns: new[] { "Id", "Calendar", "ExpensesCsv", "JournalPdf", "PlanNow", "Revision", "ShareItinerary", "Tomorrow" },
                values: new object[] { 1, false, false, false, false, 0L, false, false });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "MobileFeatureSettings");
        }
    }
}
