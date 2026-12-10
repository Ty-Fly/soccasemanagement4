using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace backend.Migrations
{
    /// <inheritdoc />
    public partial class AlertOcsfKlasse : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // US-05 AC 4: OCSF-klasse naast ernst, bron en tijdstip
            migrationBuilder.AddColumn<string>(
                name: "ClassName",
                table: "Alerts",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ClassUid",
                table: "Alerts",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ClassName",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "ClassUid",
                table: "Alerts");
        }
    }
}
