using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CommonUnderstanding.Migrations
{
    /// <inheritdoc />
    public partial class AddCommunityActionNodePlanning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CommunityActionPlanningNodes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    StewardId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    ReaderId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CommunityActionPlanningNodes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CommunityActionNodeWork",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NodeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Objective = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    SuccessMeasure = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    StartsOn = table.Column<DateOnly>(type: "date", nullable: false),
                    EndsOn = table.Column<DateOnly>(type: "date", nullable: false),
                    DependsOnId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Assumption = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    PublicEvidenceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RecordedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CommunityActionNodeWork", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CommunityActionNodeWork_CommunityActionPlanningNodes_NodeId",
                        column: x => x.NodeId,
                        principalTable: "CommunityActionPlanningNodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CommunityActionNodeWork_NodeId",
                table: "CommunityActionNodeWork",
                column: "NodeId");

            migrationBuilder.CreateIndex(
                name: "IX_CommunityActionPlanningNodes_ReaderId",
                table: "CommunityActionPlanningNodes",
                column: "ReaderId");

            migrationBuilder.CreateIndex(
                name: "IX_CommunityActionPlanningNodes_StewardId",
                table: "CommunityActionPlanningNodes",
                column: "StewardId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CommunityActionNodeWork");

            migrationBuilder.DropTable(
                name: "CommunityActionPlanningNodes");
        }
    }
}
