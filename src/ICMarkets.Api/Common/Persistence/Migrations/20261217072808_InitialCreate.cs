using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ICMarkets.Api.Common.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BlockchainSnapshots",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ChainKey = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    Height = table.Column<long>(type: "INTEGER", nullable: false),
                    Hash = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    Time = table.Column<DateTime>(type: "TEXT", nullable: false),
                    LatestUrl = table.Column<string>(type: "TEXT", maxLength: 512, nullable: false),
                    PreviousHash = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    PreviousUrl = table.Column<string>(type: "TEXT", maxLength: 512, nullable: false),
                    PeerCount = table.Column<int>(type: "INTEGER", nullable: false),
                    UnconfirmedCount = table.Column<int>(type: "INTEGER", nullable: false),
                    LastForkHeight = table.Column<long>(type: "INTEGER", nullable: true),
                    LastForkHash = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                    RawJson = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    SnapshotType = table.Column<string>(type: "TEXT", maxLength: 21, nullable: false),
                    HighGasPrice = table.Column<long>(type: "INTEGER", nullable: true),
                    MediumGasPrice = table.Column<long>(type: "INTEGER", nullable: true),
                    LowGasPrice = table.Column<long>(type: "INTEGER", nullable: true),
                    HighPriorityFee = table.Column<long>(type: "INTEGER", nullable: true),
                    MediumPriorityFee = table.Column<long>(type: "INTEGER", nullable: true),
                    LowPriorityFee = table.Column<long>(type: "INTEGER", nullable: true),
                    BaseFee = table.Column<long>(type: "INTEGER", nullable: true),
                    HighFeePerKb = table.Column<long>(type: "INTEGER", nullable: true),
                    MediumFeePerKb = table.Column<long>(type: "INTEGER", nullable: true),
                    LowFeePerKb = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BlockchainSnapshots", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BlockchainSnapshots_ChainKey_CreatedAt",
                table: "BlockchainSnapshots",
                columns: new[] { "ChainKey", "CreatedAt" },
                descending: new[] { false, true });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BlockchainSnapshots");
        }
    }
}
