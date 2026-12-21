using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ICMarkets.Api.Common.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HistoryIndexWithId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_BlockchainSnapshots_ChainKey_CreatedAt",
                table: "BlockchainSnapshots");

            migrationBuilder.CreateIndex(
                name: "IX_BlockchainSnapshots_ChainKey_CreatedAt_Id",
                table: "BlockchainSnapshots",
                columns: new[] { "ChainKey", "CreatedAt", "Id" },
                descending: new[] { false, true, true });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_BlockchainSnapshots_ChainKey_CreatedAt_Id",
                table: "BlockchainSnapshots");

            migrationBuilder.CreateIndex(
                name: "IX_BlockchainSnapshots_ChainKey_CreatedAt",
                table: "BlockchainSnapshots",
                columns: new[] { "ChainKey", "CreatedAt" },
                descending: new[] { false, true });
        }
    }
}
