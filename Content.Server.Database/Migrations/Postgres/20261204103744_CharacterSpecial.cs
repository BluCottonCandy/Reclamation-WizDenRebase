using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class CharacterSpecial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "special_agility",
                table: "profile",
                type: "integer",
                nullable: false,
                defaultValue: 5);

            migrationBuilder.AddColumn<int>(
                name: "special_charisma",
                table: "profile",
                type: "integer",
                nullable: false,
                defaultValue: 5);

            migrationBuilder.AddColumn<int>(
                name: "special_endurance",
                table: "profile",
                type: "integer",
                nullable: false,
                defaultValue: 5);

            migrationBuilder.AddColumn<int>(
                name: "special_intelligence",
                table: "profile",
                type: "integer",
                nullable: false,
                defaultValue: 5);

            migrationBuilder.AddColumn<int>(
                name: "special_luck",
                table: "profile",
                type: "integer",
                nullable: false,
                defaultValue: 5);

            migrationBuilder.AddColumn<int>(
                name: "special_perception",
                table: "profile",
                type: "integer",
                nullable: false,
                defaultValue: 5);

            migrationBuilder.AddColumn<int>(
                name: "special_strength",
                table: "profile",
                type: "integer",
                nullable: false,
                defaultValue: 5);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "special_agility",
                table: "profile");

            migrationBuilder.DropColumn(
                name: "special_charisma",
                table: "profile");

            migrationBuilder.DropColumn(
                name: "special_endurance",
                table: "profile");

            migrationBuilder.DropColumn(
                name: "special_intelligence",
                table: "profile");

            migrationBuilder.DropColumn(
                name: "special_luck",
                table: "profile");

            migrationBuilder.DropColumn(
                name: "special_perception",
                table: "profile");

            migrationBuilder.DropColumn(
                name: "special_strength",
                table: "profile");
        }
    }
}
