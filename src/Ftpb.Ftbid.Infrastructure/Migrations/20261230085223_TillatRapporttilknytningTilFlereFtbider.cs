using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ftpb.Ftbid.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TillatRapporttilknytningTilFlereFtbider : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_identifikasjonsmetadata",
                table: "identifikasjonsmetadata");

            migrationBuilder.AddPrimaryKey(
                name: "PK_identifikasjonsmetadata",
                table: "identifikasjonsmetadata",
                columns: new[] { "arkivreferanse", "ftbid" });

            migrationBuilder.CreateIndex(
                name: "IX_identifikasjonsmetadata_arkivreferanse",
                table: "identifikasjonsmetadata",
                column: "arkivreferanse",
                unique: true,
                filter: "arkivreferanse NOT LIKE 'urn:dibk:bygg:baerekraft:%'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_identifikasjonsmetadata",
                table: "identifikasjonsmetadata");

            migrationBuilder.DropIndex(
                name: "IX_identifikasjonsmetadata_arkivreferanse",
                table: "identifikasjonsmetadata");

            migrationBuilder.AddPrimaryKey(
                name: "PK_identifikasjonsmetadata",
                table: "identifikasjonsmetadata",
                column: "arkivreferanse");
        }
    }
}
