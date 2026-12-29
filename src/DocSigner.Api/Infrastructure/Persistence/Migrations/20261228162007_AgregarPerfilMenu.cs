using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace DocSigner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AgregarPerfilMenu : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PerfilMenu",
                schema: "DocSigner",
                columns: table => new
                {
                    PermisoVisualizacionId = table.Column<int>(type: "int", nullable: false),
                    MenuId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PerfilMenu", x => new { x.PermisoVisualizacionId, x.MenuId });
                    table.ForeignKey(
                        name: "FK_PerfilMenu_Menu_MenuId",
                        column: x => x.MenuId,
                        principalSchema: "DocSigner",
                        principalTable: "Menu",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PerfilMenu_PermisoVisualizacion_PermisoVisualizacionId",
                        column: x => x.PermisoVisualizacionId,
                        principalSchema: "DocSigner",
                        principalTable: "PermisoVisualizacion",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                schema: "DocSigner",
                table: "Menu",
                columns: new[] { "Id", "Acronimo", "CreadoPor", "Descripcion", "EliminadoPor", "EsEliminado", "FechaCreacion", "FechaEliminacion", "FechaModificacion", "Icono", "ModificadoPor", "Orden", "Ruta" },
                values: new object[,]
                {
                    { new Guid("6d656e75-0000-0000-0000-000000000001"), "CONSULTA", new Guid("00000000-0000-0000-0000-000000000000"), "Consulta de Solicitudes", null, false, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), null, null, "pi pi-search", null, 1, "/visualizador-solicitudes-docsigner" },
                    { new Guid("6d656e75-0000-0000-0000-000000000002"), "NUEVA", new Guid("00000000-0000-0000-0000-000000000000"), "Nueva solicitud", null, false, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), null, null, "pi pi-file-edit", null, 2, "/nueva-solicitud-docsigner" },
                    { new Guid("6d656e75-0000-0000-0000-000000000003"), "USUARIOS", new Guid("00000000-0000-0000-0000-000000000000"), "Administración de usuarios", null, false, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), null, null, "pi pi-users", null, 3, "/gestion-usuarios-entidad-docsigner" },
                    { new Guid("6d656e75-0000-0000-0000-000000000004"), "GRUPOS", new Guid("00000000-0000-0000-0000-000000000000"), "Grupos", null, false, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), null, null, "pi pi-sitemap", null, 4, "/gestion-grupos-docsigner" }
                });

            migrationBuilder.UpdateData(
                schema: "DocSigner",
                table: "PermisoVisualizacion",
                keyColumn: "Id",
                keyValue: 1,
                column: "Descripcion",
                value: "Usuario");

            migrationBuilder.InsertData(
                schema: "DocSigner",
                table: "PerfilMenu",
                columns: new[] { "MenuId", "PermisoVisualizacionId" },
                values: new object[,]
                {
                    { new Guid("6d656e75-0000-0000-0000-000000000001"), 1 },
                    { new Guid("6d656e75-0000-0000-0000-000000000001"), 2 },
                    { new Guid("6d656e75-0000-0000-0000-000000000002"), 2 },
                    { new Guid("6d656e75-0000-0000-0000-000000000003"), 2 },
                    { new Guid("6d656e75-0000-0000-0000-000000000004"), 2 }
                });

            migrationBuilder.CreateIndex(
                name: "IX_PerfilMenu_MenuId",
                schema: "DocSigner",
                table: "PerfilMenu",
                column: "MenuId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PerfilMenu",
                schema: "DocSigner");

            migrationBuilder.DeleteData(
                schema: "DocSigner",
                table: "Menu",
                keyColumn: "Id",
                keyValue: new Guid("6d656e75-0000-0000-0000-000000000001"));

            migrationBuilder.DeleteData(
                schema: "DocSigner",
                table: "Menu",
                keyColumn: "Id",
                keyValue: new Guid("6d656e75-0000-0000-0000-000000000002"));

            migrationBuilder.DeleteData(
                schema: "DocSigner",
                table: "Menu",
                keyColumn: "Id",
                keyValue: new Guid("6d656e75-0000-0000-0000-000000000003"));

            migrationBuilder.DeleteData(
                schema: "DocSigner",
                table: "Menu",
                keyColumn: "Id",
                keyValue: new Guid("6d656e75-0000-0000-0000-000000000004"));

            migrationBuilder.UpdateData(
                schema: "DocSigner",
                table: "PermisoVisualizacion",
                keyColumn: "Id",
                keyValue: 1,
                column: "Descripcion",
                value: "Visualizador");
        }
    }
}
