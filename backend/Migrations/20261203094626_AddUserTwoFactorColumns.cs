using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace backend.Migrations
{
    /// <inheritdoc />
    public partial class AddUserTwoFactorColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
{
    migrationBuilder.AddColumn<long>(
        name: "LastTwoFactorCounter",
        table: "Users",
        type: "bigint",
        nullable: false,
        defaultValue: -1L);

    migrationBuilder.AddColumn<bool>(
        name: "TwoFactorEnabled",
        table: "Users",
        type: "bit",
        nullable: false,
        defaultValue: false);

    migrationBuilder.AddColumn<string>(
        name: "TwoFactorSecretProtected",
        table: "Users",
        type: "nvarchar(max)",
        nullable: true);
}

protected override void Down(MigrationBuilder migrationBuilder)
{
    migrationBuilder.DropColumn(name: "LastTwoFactorCounter", table: "Users");
    migrationBuilder.DropColumn(name: "TwoFactorEnabled", table: "Users");
    migrationBuilder.DropColumn(name: "TwoFactorSecretProtected", table: "Users");
}
    }
}
