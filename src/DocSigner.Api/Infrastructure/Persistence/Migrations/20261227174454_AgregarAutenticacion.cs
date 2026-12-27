using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DocSigner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AgregarAutenticacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "BloqueadoHasta",
                schema: "DocSigner",
                table: "UsuarioEntidad",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "IntentosFallidos",
                schema: "DocSigner",
                table: "UsuarioEntidad",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "PasswordHash",
                schema: "DocSigner",
                table: "UsuarioEntidad",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SelloSeguridad",
                schema: "DocSigner",
                table: "UsuarioEntidad",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BloqueadoHasta",
                schema: "DocSigner",
                table: "UsuarioEntidad");

            migrationBuilder.DropColumn(
                name: "IntentosFallidos",
                schema: "DocSigner",
                table: "UsuarioEntidad");

            migrationBuilder.DropColumn(
                name: "PasswordHash",
                schema: "DocSigner",
                table: "UsuarioEntidad");

            migrationBuilder.DropColumn(
                name: "SelloSeguridad",
                schema: "DocSigner",
                table: "UsuarioEntidad");
        }
    }
}
