using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CommonUnderstanding.Migrations
{
    /// <inheritdoc />
    public partial class AddNodeExchange : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CommunityActionNodeExchanges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequesterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProviderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Need = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    Needed = table.Column<int>(type: "int", nullable: false),
                    FirstOption = table.Column<int>(type: "int", nullable: true),
                    SecondOption = table.Column<int>(type: "int", nullable: true),
                    Committed = table.Column<int>(type: "int", nullable: true),
                    DecisionNote = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    Delivered = table.Column<int>(type: "int", nullable: true),
                    Version = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CommunityActionNodeExchanges", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CommunityActionVolunteerCapacity",
                columns: table => new
                {
                    NodeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    Confirmed = table.Column<int>(type: "int", nullable: false),
                    Allocated = table.Column<int>(type: "int", nullable: false),
                    Version = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CommunityActionVolunteerCapacity", x => new { x.NodeId, x.Day });
                });

            migrationBuilder.CreateIndex(
                name: "IX_CommunityActionNodeExchanges_ProviderId",
                table: "CommunityActionNodeExchanges",
                column: "ProviderId");

            migrationBuilder.CreateIndex(
                name: "IX_CommunityActionNodeExchanges_RequesterId",
                table: "CommunityActionNodeExchanges",
                column: "RequesterId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CommunityActionNodeExchanges");

            migrationBuilder.DropTable(
                name: "CommunityActionVolunteerCapacity");
        }
    }
}
