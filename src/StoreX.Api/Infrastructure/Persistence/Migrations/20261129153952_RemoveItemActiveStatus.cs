using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StoreX.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveItemActiveStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsActive",
                schema: "catalog",
                table: "Items");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                schema: "catalog",
                table: "Items",
                type: "bit",
                nullable: false,
                defaultValue: true);
        }
    }
}
