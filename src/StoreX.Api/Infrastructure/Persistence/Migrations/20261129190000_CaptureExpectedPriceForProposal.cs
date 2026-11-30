using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StoreX.Api.Infrastructure.Persistence.Migrations;

public sealed partial class CaptureExpectedPriceForProposal : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "ExpectedCurrentPriceId",
            schema: "catalog",
            table: "PriceProposalLines",
            type: "uniqueidentifier",
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ExpectedCurrentPriceId",
            schema: "catalog",
            table: "PriceProposalLines");
    }
}
