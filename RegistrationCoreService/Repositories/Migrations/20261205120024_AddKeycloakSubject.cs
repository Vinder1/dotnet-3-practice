using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RegistrationCoreService.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class AddKeycloakSubject : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "KeycloakSubject",
                table: "Users",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_KeycloakSubject",
                table: "Users",
                column: "KeycloakSubject",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_KeycloakSubject",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "KeycloakSubject",
                table: "Users");
        }
    }
}
