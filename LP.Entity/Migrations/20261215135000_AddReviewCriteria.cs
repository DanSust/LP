using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LP.Entity.Migrations;

public partial class AddReviewCriteria : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ReviewCriteria",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Code = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                SortOrder = table.Column<int>(type: "int", nullable: false),
                IsActive = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_ReviewCriteria", x => x.Id));

        migrationBuilder.CreateIndex("IX_ReviewCriteria_Code", "ReviewCriteria", "Code", unique: true);
        migrationBuilder.InsertData(
            table: "ReviewCriteria",
            columns: new[] { "Id", "Code", "Name", "SortOrder", "IsActive" },
            values: new object[,]
            {
                { Guid.Parse("bb60c34c-e6e3-48ca-952b-5be6c60945d1"), "communication", "Вежливое и интересное общение", 1, true },
                { Guid.Parse("bb60c34c-e6e3-48ca-952b-5be6c60945d2"), "profileMatch", "Профиль соответствует человеку", 2, true },
                { Guid.Parse("bb60c34c-e6e3-48ca-952b-5be6c60945d3"), "comfortable", "Мне было комфортно и безопасно", 3, true }
            });
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("ReviewCriteria");
}
