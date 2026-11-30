using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StoreX.Api.Infrastructure.Persistence.Migrations;

public partial class EnforceSingleOpenPricePerItem : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF EXISTS
            (
                SELECT ItemId
                FROM catalog.Prices
                WHERE ValidToUtc IS NULL
                GROUP BY ItemId
                HAVING COUNT(*) > 1
            )
                THROW 51000, 'Cannot enforce one open price per item: duplicate open prices already exist.', 1;
            """);

        migrationBuilder.CreateIndex(
            name: "UX_Prices_ItemId_Open",
            schema: "catalog",
            table: "Prices",
            column: "ItemId",
            unique: true,
            filter: "[ValidToUtc] IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_Prices_ItemId_ValidFromUtc",
            schema: "catalog",
            table: "Prices",
            columns: new[] { "ItemId", "ValidFromUtc" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "UX_Prices_ItemId_Open",
            schema: "catalog",
            table: "Prices");

        migrationBuilder.DropIndex(
            name: "IX_Prices_ItemId_ValidFromUtc",
            schema: "catalog",
            table: "Prices");
    }
}
