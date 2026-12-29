using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DocSigner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AgregarMenuEntidades : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                schema: "DocSigner",
                table: "Menu",
                columns: new[] { "Id", "Acronimo", "CreadoPor", "Descripcion", "EliminadoPor", "EsEliminado", "FechaCreacion", "FechaEliminacion", "FechaModificacion", "Icono", "ModificadoPor", "Orden", "Ruta" },
                values: new object[] { new Guid("6d656e75-0000-0000-0000-000000000005"), "ENTIDADES", new Guid("00000000-0000-0000-0000-000000000000"), "Entidades", null, false, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), null, null, "pi pi-building", null, 5, "/gestion-entidades-docsigner" });

            migrationBuilder.InsertData(
                schema: "DocSigner",
                table: "PerfilMenu",
                columns: new[] { "MenuId", "PermisoVisualizacionId" },
                values: new object[] { new Guid("6d656e75-0000-0000-0000-000000000005"), 2 });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                schema: "DocSigner",
                table: "PerfilMenu",
                keyColumns: new[] { "MenuId", "PermisoVisualizacionId" },
                keyValues: new object[] { new Guid("6d656e75-0000-0000-0000-000000000005"), 2 });

            migrationBuilder.DeleteData(
                schema: "DocSigner",
                table: "Menu",
                keyColumn: "Id",
                keyValue: new Guid("6d656e75-0000-0000-0000-000000000005"));
        }
    }
}
