using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DocSigner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AgregarClaveTemporal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "DebeCambiarContrasena",
                schema: "DocSigner",
                table: "UsuarioEntidad",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "TokenRestablecimientoExpira",
                schema: "DocSigner",
                table: "UsuarioEntidad",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TokenRestablecimientoHash",
                schema: "DocSigner",
                table: "UsuarioEntidad",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DebeCambiarContrasena",
                schema: "DocSigner",
                table: "UsuarioEntidad");

            migrationBuilder.DropColumn(
                name: "TokenRestablecimientoExpira",
                schema: "DocSigner",
                table: "UsuarioEntidad");

            migrationBuilder.DropColumn(
                name: "TokenRestablecimientoHash",
                schema: "DocSigner",
                table: "UsuarioEntidad");
        }
    }
}
