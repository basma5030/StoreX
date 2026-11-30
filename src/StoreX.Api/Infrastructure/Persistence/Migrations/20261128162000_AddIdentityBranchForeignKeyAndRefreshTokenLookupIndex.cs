using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using StoreX.Api.Infrastructure.Persistence;

#nullable disable

namespace StoreX.Api.Infrastructure.Persistence.Migrations;

[DbContext(typeof(StoreXDbContext))]
[Migration("20261128162000_AddIdentityBranchForeignKeyAndRefreshTokenLookupIndex")]
public partial class AddIdentityBranchForeignKeyAndRefreshTokenLookupIndex : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF EXISTS
            (
                SELECT 1
                FROM [identity].[Users] AS [Users]
                LEFT JOIN [organization].[Branches] AS [Branches]
                    ON [Users].[BranchId] = [Branches].[Id]
                WHERE [Users].[BranchId] IS NOT NULL
                    AND [Branches].[Id] IS NULL
            )
            BEGIN
                THROW 51001,
                    'Cannot add the Identity branch constraint: existing users reference a missing branch. Correct orphaned BranchId values first.',
                    1;
            END;
            """);

        migrationBuilder.AddForeignKey(
            name: "FK_Users_Branches_BranchId",
            schema: "identity",
            table: "Users",
            column: "BranchId",
            principalSchema: "organization",
            principalTable: "Branches",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.DropIndex(
            name: "IX_RefreshTokens_UserId",
            schema: "identity",
            table: "RefreshTokens");

        migrationBuilder.CreateIndex(
            name: "IX_RefreshTokens_UserId_RevokedAtUtc",
            schema: "identity",
            table: "RefreshTokens",
            columns: new[] { "UserId", "RevokedAtUtc" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Users_Branches_BranchId",
            schema: "identity",
            table: "Users");

        migrationBuilder.DropIndex(
            name: "IX_RefreshTokens_UserId_RevokedAtUtc",
            schema: "identity",
            table: "RefreshTokens");

        migrationBuilder.CreateIndex(
            name: "IX_RefreshTokens_UserId",
            schema: "identity",
            table: "RefreshTokens",
            column: "UserId");
    }
}
