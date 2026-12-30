using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DocSigner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AbrirFirmaMasivaAUsuarios : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                schema: "DocSigner",
                table: "PerfilMenu",
                columns: new[] { "MenuId", "PermisoVisualizacionId" },
                values: new object[] { new Guid("6d656e75-0000-0000-0000-000000000006"), 1 });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                schema: "DocSigner",
                table: "PerfilMenu",
                keyColumns: new[] { "MenuId", "PermisoVisualizacionId" },
                keyValues: new object[] { new Guid("6d656e75-0000-0000-0000-000000000006"), 1 });
        }
    }
}
