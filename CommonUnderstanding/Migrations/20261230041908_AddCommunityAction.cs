using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CommonUnderstanding.Migrations
{
    /// <inheritdoc />
    public partial class AddCommunityAction : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CommunityActionRequests",
                columns: table => new
                {
                    Id = table.Column<int>(nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1")
                        .Annotation("Npgsql:ValueGenerationStrategy", Npgsql.EntityFrameworkCore.PostgreSQL.Metadata.NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OwnerId = table.Column<string>(maxLength: 128, nullable: false),
                    Title = table.Column<string>(maxLength: 120, nullable: false),
                    Description = table.Column<string>(maxLength: 2000, nullable: false),
                    Location = table.Column<string>(maxLength: 120, nullable: true),
                    AcceptedAccountId = table.Column<string>(maxLength: 128, nullable: true),
                    Closed = table.Column<bool>(nullable: false),
                    Revision = table.Column<int>(nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CommunityActionRequests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CommunityActionResponses",
                columns: table => new
                {
                    RequestId = table.Column<int>(nullable: false),
                    AccountId = table.Column<string>(maxLength: 128, nullable: false),
                    DisplayName = table.Column<string>(maxLength: 120, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CommunityActionResponses", x => new { x.RequestId, x.AccountId });
                    table.ForeignKey(
                        name: "FK_CommunityActionResponses_CommunityActionRequests_RequestId",
                        column: x => x.RequestId,
                        principalTable: "CommunityActionRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CommunityActionResponses");

            migrationBuilder.DropTable(
                name: "CommunityActionRequests");
        }
    }
}
