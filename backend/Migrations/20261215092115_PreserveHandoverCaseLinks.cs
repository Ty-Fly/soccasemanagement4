using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace backend.Migrations
{
    /// <inheritdoc />
    public partial class PreserveHandoverCaseLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "HandoverItemCases",
                columns: table => new
                {
                    HandoverItemId = table.Column<int>(type: "int", nullable: false),
                    LinkedCasesId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HandoverItemCases", x => new { x.HandoverItemId, x.LinkedCasesId });
                    table.ForeignKey(
                        name: "FK_HandoverItemCases_Cases_LinkedCasesId",
                        column: x => x.LinkedCasesId,
                        principalTable: "Cases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_HandoverItemCases_HandoverItems_HandoverItemId",
                        column: x => x.HandoverItemId,
                        principalTable: "HandoverItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HandoverItemCases_LinkedCasesId",
                table: "HandoverItemCases",
                column: "LinkedCasesId");

            migrationBuilder.Sql("""
                INSERT INTO HandoverItemCases (HandoverItemId, LinkedCasesId)
                SELECT HandoverItemId, Id FROM Cases WHERE HandoverItemId IS NOT NULL;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_Cases_HandoverItems_HandoverItemId",
                table: "Cases");

            migrationBuilder.DropIndex(
                name: "IX_Cases_HandoverItemId",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "HandoverItemId",
                table: "Cases");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "HandoverItemId",
                table: "Cases",
                type: "int",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE Cases
                SET HandoverItemId = links.HandoverItemId
                FROM Cases
                INNER JOIN (
                    SELECT LinkedCasesId, MAX(HandoverItemId) AS HandoverItemId
                    FROM HandoverItemCases
                    GROUP BY LinkedCasesId
                ) links ON links.LinkedCasesId = Cases.Id;
                """);

            migrationBuilder.DropTable(name: "HandoverItemCases");

            migrationBuilder.CreateIndex(
                name: "IX_Cases_HandoverItemId",
                table: "Cases",
                column: "HandoverItemId");

            migrationBuilder.AddForeignKey(
                name: "FK_Cases_HandoverItems_HandoverItemId",
                table: "Cases",
                column: "HandoverItemId",
                principalTable: "HandoverItems",
                principalColumn: "Id");
        }
    }
}
