using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ToolMesh.Infrastructure.Persistence;

#nullable disable

namespace ToolMesh.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ToolMeshDbContext))]
[Migration("20261115070000_Phase2EmailVerificationAndPasswordReset")]
public sealed class Phase2EmailVerificationAndPasswordReset : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "EmailVerificationTokenHash",
            table: "Users",
            type: "character varying(64)",
            maxLength: 64,
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "EmailVerificationTokenExpiresAtUtc",
            table: "Users",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PasswordResetTokenHash",
            table: "Users",
            type: "character varying(64)",
            maxLength: 64,
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "PasswordResetTokenExpiresAtUtc",
            table: "Users",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_Users_EmailVerificationTokenHash",
            table: "Users",
            column: "EmailVerificationTokenHash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Users_PasswordResetTokenHash",
            table: "Users",
            column: "PasswordResetTokenHash",
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Users_EmailVerificationTokenHash",
            table: "Users");

        migrationBuilder.DropIndex(
            name: "IX_Users_PasswordResetTokenHash",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "EmailVerificationTokenHash",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "EmailVerificationTokenExpiresAtUtc",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "PasswordResetTokenHash",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "PasswordResetTokenExpiresAtUtc",
            table: "Users");
    }
}
