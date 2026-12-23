using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TravelCompanion.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPlacePhotos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PlacePhotos",
                columns: table => new
                {
                    PlaceId = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false),
                    Content = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlacePhotos", x => x.PlaceId);
                    table.CheckConstraint("CK_PlacePhotos_Content", "octet_length(\"Content\") BETWEEN 1 AND 4194304");
                });

            migrationBuilder.Sql("""
                CREATE FUNCTION bump_place_photo_version()
                RETURNS trigger AS $$
                BEGIN
                    PERFORM bump_mobile_data_version('place-photos:global');
                    RETURN COALESCE(NEW, OLD);
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER place_photos_mobile_version
                AFTER INSERT OR UPDATE OR DELETE ON "PlacePhotos"
                FOR EACH ROW EXECUTE FUNCTION bump_place_photo_version();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PlacePhotos");
            migrationBuilder.Sql("""
                DROP FUNCTION bump_place_photo_version();
                DELETE FROM "MobileDataVersions" WHERE "Scope" = 'place-photos:global';
                """);
        }
    }
}
