using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using StoreX.Api.Infrastructure.Persistence;

#nullable disable

namespace StoreX.Api.Infrastructure.Persistence.Migrations;

[DbContext(typeof(StoreXDbContext))]
[Migration("20261129190000_CaptureExpectedPriceForProposal")]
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
