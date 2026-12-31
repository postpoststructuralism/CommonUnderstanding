using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CommonUnderstanding.Migrations
{
    /// <inheritdoc />
    public partial class AddEconomicNodeNetwork : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CommunityActionNodeListings",
                columns: table => new
                {
                    NodeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    AreaServed = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: true),
                    Themes = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CommunityActionNodeListings", x => x.NodeId);
                    table.ForeignKey(
                        name: "FK_CommunityActionNodeListings_CommunityActionPlanningNodes_NodeId",
                        column: x => x.NodeId,
                        principalTable: "CommunityActionPlanningNodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CommunityActionNodeConnections",
                columns: table => new
                {
                    FromId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ToId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    Accepted = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CommunityActionNodeConnections", x => new { x.FromId, x.ToId, x.Kind });
                    table.ForeignKey(
                        name: "FK_CommunityActionNodeConnections_CommunityActionNodeListings_FromId",
                        column: x => x.FromId,
                        principalTable: "CommunityActionNodeListings",
                        principalColumn: "NodeId");
                    table.ForeignKey(
                        name: "FK_CommunityActionNodeConnections_CommunityActionNodeListings_ToId",
                        column: x => x.ToId,
                        principalTable: "CommunityActionNodeListings",
                        principalColumn: "NodeId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_CommunityActionNodeConnections_ToId",
                table: "CommunityActionNodeConnections",
                column: "ToId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CommunityActionNodeConnections");

            migrationBuilder.DropTable(
                name: "CommunityActionNodeListings");
        }
    }
}
