using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace backend.Migrations
{
    /// <inheritdoc />
    public partial class ObservablesEnSlaReactie : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // US-12: Name heet nu Value, bestaande waarden blijven bewaard
            migrationBuilder.RenameColumn(
                name: "Name",
                table: "Observables",
                newName: "Value");

            migrationBuilder.AddColumn<int>(
                name: "AlertId",
                table: "Observables",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Role",
                table: "Observables",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "Onbekend");

            // US-14: eerste openbare SOC-reactie, stopt de SLA
            migrationBuilder.AddColumn<DateTime>(
                name: "FirstResponseAt",
                table: "Cases",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Observables_AlertId",
                table: "Observables",
                column: "AlertId");

            migrationBuilder.CreateIndex(
                name: "IX_Observables_TenantId_AlertId",
                table: "Observables",
                columns: new[] { "TenantId", "AlertId" });

            migrationBuilder.AddForeignKey(
                name: "FK_Observables_Alerts_AlertId",
                table: "Observables",
                column: "AlertId",
                principalTable: "Alerts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Observables_Alerts_AlertId",
                table: "Observables");

            migrationBuilder.DropIndex(
                name: "IX_Observables_AlertId",
                table: "Observables");

            migrationBuilder.DropIndex(
                name: "IX_Observables_TenantId_AlertId",
                table: "Observables");

            migrationBuilder.DropColumn(
                name: "AlertId",
                table: "Observables");

            migrationBuilder.DropColumn(
                name: "Role",
                table: "Observables");

            migrationBuilder.DropColumn(
                name: "FirstResponseAt",
                table: "Cases");

            migrationBuilder.RenameColumn(
                name: "Value",
                table: "Observables",
                newName: "Name");
        }
    }
}
