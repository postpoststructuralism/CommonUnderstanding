using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CommonUnderstanding.Migrations
{
    /// <inheritdoc />
    public partial class AddEconomicNodeDraftProfile : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AreaServed",
                table: "CommunityActionPlanningNodes",
                type: "nvarchar(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Contributions",
                table: "CommunityActionPlanningNodes",
                type: "nvarchar(600)",
                maxLength: 600,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Needs",
                table: "CommunityActionPlanningNodes",
                type: "nvarchar(600)",
                maxLength: 600,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Purpose",
                table: "CommunityActionPlanningNodes",
                type: "nvarchar(600)",
                maxLength: 600,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Themes",
                table: "CommunityActionPlanningNodes",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AreaServed",
                table: "CommunityActionPlanningNodes");

            migrationBuilder.DropColumn(
                name: "Contributions",
                table: "CommunityActionPlanningNodes");

            migrationBuilder.DropColumn(
                name: "Needs",
                table: "CommunityActionPlanningNodes");

            migrationBuilder.DropColumn(
                name: "Purpose",
                table: "CommunityActionPlanningNodes");

            migrationBuilder.DropColumn(
                name: "Themes",
                table: "CommunityActionPlanningNodes");
        }
    }
}
