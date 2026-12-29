using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace DocSigner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AgregarMenuFirmaTurnos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                schema: "DocSigner",
                table: "Menu",
                columns: new[] { "Id", "Acronimo", "CreadoPor", "Descripcion", "EliminadoPor", "EsEliminado", "FechaCreacion", "FechaEliminacion", "FechaModificacion", "Icono", "ModificadoPor", "Orden", "Ruta" },
                values: new object[,]
                {
                    { new Guid("6d656e75-0000-0000-0000-000000000006"), "TURNOS", new Guid("00000000-0000-0000-0000-000000000000"), "Firma por turnos", null, false, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), null, null, "pi pi-sort-numeric-down", null, 6, "/solicitudes-turnos-docsigner" },
                    { new Guid("6d656e75-0000-0000-0000-000000000007"), "CERTIFICADOS", new Guid("00000000-0000-0000-0000-000000000000"), "Certificados de la empresa", null, false, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), null, null, "pi pi-verified", null, 7, "/gestion-certificados-docsigner" }
                });

            migrationBuilder.InsertData(
                schema: "DocSigner",
                table: "PerfilMenu",
                columns: new[] { "MenuId", "PermisoVisualizacionId" },
                values: new object[,]
                {
                    { new Guid("6d656e75-0000-0000-0000-000000000006"), 2 },
                    { new Guid("6d656e75-0000-0000-0000-000000000007"), 2 }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                schema: "DocSigner",
                table: "PerfilMenu",
                keyColumns: new[] { "MenuId", "PermisoVisualizacionId" },
                keyValues: new object[] { new Guid("6d656e75-0000-0000-0000-000000000006"), 2 });

            migrationBuilder.DeleteData(
                schema: "DocSigner",
                table: "PerfilMenu",
                keyColumns: new[] { "MenuId", "PermisoVisualizacionId" },
                keyValues: new object[] { new Guid("6d656e75-0000-0000-0000-000000000007"), 2 });

            migrationBuilder.DeleteData(
                schema: "DocSigner",
                table: "Menu",
                keyColumn: "Id",
                keyValue: new Guid("6d656e75-0000-0000-0000-000000000006"));

            migrationBuilder.DeleteData(
                schema: "DocSigner",
                table: "Menu",
                keyColumn: "Id",
                keyValue: new Guid("6d656e75-0000-0000-0000-000000000007"));
        }
    }
}
