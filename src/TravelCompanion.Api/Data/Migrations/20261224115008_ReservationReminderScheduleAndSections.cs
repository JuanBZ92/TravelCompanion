using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TravelCompanion.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ReservationReminderScheduleAndSections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReminderAtUtc",
                table: "Reservations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Assistant",
                table: "MobileFeatureSettings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "Journal",
                table: "MobileFeatureSettings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.UpdateData(
                table: "MobileFeatureSettings",
                keyColumn: "Id",
                keyValue: 1,
                columns: new[] { "Assistant", "Journal" },
                values: new object[] { false, false });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ReminderAtUtc",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "Assistant",
                table: "MobileFeatureSettings");

            migrationBuilder.DropColumn(
                name: "Journal",
                table: "MobileFeatureSettings");
        }
    }
}
