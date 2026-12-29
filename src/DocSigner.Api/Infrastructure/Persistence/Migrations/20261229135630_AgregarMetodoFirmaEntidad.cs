using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DocSigner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AgregarMetodoFirmaEntidad : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MetodoFirma",
                schema: "DocSigner",
                table: "Entidad",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MetodoFirma",
                schema: "DocSigner",
                table: "Entidad");
        }
    }
}
