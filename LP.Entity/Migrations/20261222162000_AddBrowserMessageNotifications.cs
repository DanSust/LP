using LP.Entity;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LP.Entity.Migrations;

[DbContext(typeof(ApplicationContext))]
[Migration("20261222162000_AddBrowserMessageNotifications")]
public sealed class AddBrowserMessageNotifications : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "SendBrowserNotifications",
            table: "Profiles",
            type: "bit",
            nullable: false,
            defaultValue: false);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "SendBrowserNotifications",
            table: "Profiles");
    }
}
