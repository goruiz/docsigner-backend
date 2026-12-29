using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DocSigner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CambiarRutaUsuarios : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                schema: "DocSigner",
                table: "Menu",
                keyColumn: "Id",
                keyValue: new Guid("6d656e75-0000-0000-0000-000000000003"),
                column: "Ruta",
                value: "/gestion-usuarios");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                schema: "DocSigner",
                table: "Menu",
                keyColumn: "Id",
                keyValue: new Guid("6d656e75-0000-0000-0000-000000000003"),
                column: "Ruta",
                value: "/gestion-usuarios-entidad-docsigner");
        }
    }
}
