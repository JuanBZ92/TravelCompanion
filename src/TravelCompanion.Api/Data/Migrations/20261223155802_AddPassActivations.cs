using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TravelCompanion.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPassActivations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PassActivations",
                columns: table => new
                {
                    SourceSessionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActivationId = table.Column<Guid>(type: "uuid", nullable: false),
                    PaidSessionId = table.Column<Guid>(type: "uuid", nullable: false),
                    GrantId = table.Column<Guid>(type: "uuid", nullable: false),
                    TripId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PassActivations", x => x.SourceSessionId);
                    table.ForeignKey(
                        name: "FK_PassActivations_AppUserSessions_PaidSessionId",
                        column: x => x.PaidSessionId,
                        principalTable: "AppUserSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PassActivations_AppUserSessions_SourceSessionId",
                        column: x => x.SourceSessionId,
                        principalTable: "AppUserSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PassActivations_BuilderAccessGrants_GrantId",
                        column: x => x.GrantId,
                        principalTable: "BuilderAccessGrants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PassActivations_Trips_TripId",
                        column: x => x.TripId,
                        principalTable: "Trips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PassActivations_GrantId",
                table: "PassActivations",
                column: "GrantId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PassActivations_PaidSessionId",
                table: "PassActivations",
                column: "PaidSessionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PassActivations_TripId",
                table: "PassActivations",
                column: "TripId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PassActivations");
        }
    }
}
