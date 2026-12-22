using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.Migrations;

[DbContext(typeof(GameContext))]
[Migration("20261220000000_FixFriendshipTriggerTimestamps")]
public class FixFriendshipTriggerTimestamps : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        ShiftFriendshipTriggers(migrationBuilder, TimeSpan.FromHours(9).Ticks);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        ShiftFriendshipTriggers(migrationBuilder, -TimeSpan.FromHours(9).Ticks);

    private static void ShiftFriendshipTriggers(MigrationBuilder migrationBuilder, long offset)
    {
        migrationBuilder.Sql($"""
            UPDATE "Triggers"
            SET "CreatedAt" = "CreatedAt" + ({offset})
            WHERE "Type" IN ({(int)Trigger.SendFriendShipPoint}, {(int)Trigger.GetFriendShipPoint})
                AND "CreatedAt" > 0
            """);
    }
}
