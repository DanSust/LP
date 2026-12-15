using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LP.Entity.Migrations;

public partial class NormalizeChatReviewCriteria : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ChatReviewCriteria",
            columns: table => new
            {
                ChatReviewId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ReviewCriterionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ChatReviewCriteria", x => new { x.ChatReviewId, x.ReviewCriterionId });
                table.ForeignKey(
                    name: "FK_ChatReviewCriteria_ChatReviews_ChatReviewId",
                    column: x => x.ChatReviewId,
                    principalTable: "ChatReviews",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_ChatReviewCriteria_ReviewCriteria_ReviewCriterionId",
                    column: x => x.ReviewCriterionId,
                    principalTable: "ReviewCriteria",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ChatReviewCriteria_ReviewCriterionId",
            table: "ChatReviewCriteria",
            column: "ReviewCriterionId");

        migrationBuilder.Sql("""
            INSERT INTO [ChatReviewCriteria] ([ChatReviewId], [ReviewCriterionId])
            SELECT review.[Id], criterion.[Id]
            FROM [ChatReviews] AS review
            INNER JOIN [ReviewCriteria] AS criterion ON criterion.[Code] = 'communication'
            WHERE review.[Communication] = 1;

            INSERT INTO [ChatReviewCriteria] ([ChatReviewId], [ReviewCriterionId])
            SELECT review.[Id], criterion.[Id]
            FROM [ChatReviews] AS review
            INNER JOIN [ReviewCriteria] AS criterion ON criterion.[Code] = 'profileMatch'
            WHERE review.[ProfileMatch] = 1;

            INSERT INTO [ChatReviewCriteria] ([ChatReviewId], [ReviewCriterionId])
            SELECT review.[Id], criterion.[Id]
            FROM [ChatReviews] AS review
            INNER JOIN [ReviewCriteria] AS criterion ON criterion.[Code] = 'comfortable'
            WHERE review.[Comfortable] = 1;
            """);

        migrationBuilder.DropColumn(name: "Communication", table: "ChatReviews");
        migrationBuilder.DropColumn(name: "ProfileMatch", table: "ChatReviews");
        migrationBuilder.DropColumn(name: "Comfortable", table: "ChatReviews");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(name: "Communication", table: "ChatReviews", type: "bit", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<bool>(name: "ProfileMatch", table: "ChatReviews", type: "bit", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<bool>(name: "Comfortable", table: "ChatReviews", type: "bit", nullable: false, defaultValue: false);

        migrationBuilder.Sql("""
            UPDATE review SET [Communication] = 1
            FROM [ChatReviews] AS review
            INNER JOIN [ChatReviewCriteria] AS link ON link.[ChatReviewId] = review.[Id]
            INNER JOIN [ReviewCriteria] AS criterion ON criterion.[Id] = link.[ReviewCriterionId]
            WHERE criterion.[Code] = 'communication';

            UPDATE review SET [ProfileMatch] = 1
            FROM [ChatReviews] AS review
            INNER JOIN [ChatReviewCriteria] AS link ON link.[ChatReviewId] = review.[Id]
            INNER JOIN [ReviewCriteria] AS criterion ON criterion.[Id] = link.[ReviewCriterionId]
            WHERE criterion.[Code] = 'profileMatch';

            UPDATE review SET [Comfortable] = 1
            FROM [ChatReviews] AS review
            INNER JOIN [ChatReviewCriteria] AS link ON link.[ChatReviewId] = review.[Id]
            INNER JOIN [ReviewCriteria] AS criterion ON criterion.[Id] = link.[ReviewCriterionId]
            WHERE criterion.[Code] = 'comfortable';
            """);
        migrationBuilder.DropTable(name: "ChatReviewCriteria");
    }
}
