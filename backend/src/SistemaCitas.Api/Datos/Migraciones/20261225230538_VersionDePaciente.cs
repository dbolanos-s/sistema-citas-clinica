using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SistemaCitas.Api.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class VersionDePaciente : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "Version",
                table: "Pacientes",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Version",
                table: "Pacientes");
        }
    }
}
