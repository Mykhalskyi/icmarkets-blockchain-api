using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ICMarkets.Api.Common.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ComposeFeesInsteadOfInheritance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SnapshotType",
                table: "BlockchainSnapshots");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SnapshotType",
                table: "BlockchainSnapshots",
                type: "TEXT",
                maxLength: 21,
                nullable: false,
                defaultValue: "");
        }
    }
}
