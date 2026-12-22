using Phantom.Server.Database;
using Phantom.Server.Models;

namespace Phantom.Server.Services;

internal static partial class GuildService
{
    private const int DailyMemberActivityLimit = 100;

    internal static void SaveDailyMissionClaim(User user, DateOnly day, int previousPoints, int earnedPoints)
    {
        if (earnedPoints > 0)
        {
            var saved = Change<bool>((_, guilds) =>
            {
                var guild = guilds.Find(guild => guild.Members.ContainsKey(user.ID));
                if (guild is null)
                    return Fail<bool>(404, "not_member");

                int alreadyCredited = guilds.Sum(guild =>
                    guild.ActivityByDay.GetValueOrDefault(day)?.GetValueOrDefault(user.ID) ?? 0);
                int remaining = DailyMemberActivityLimit - Math.Max(previousPoints, alreadyCredited);
                int credit = Math.Min(earnedPoints, remaining);
                if (credit <= 0)
                    return Fail<bool>(409, "daily_limit");

                foreach (var expired in guild.ActivityByDay.Keys.Where(date => date < day.AddDays(-6)).ToArray())
                    guild.ActivityByDay.Remove(expired);
                if (!guild.ActivityByDay.TryGetValue(day, out var contributions))
                    guild.ActivityByDay[day] = contributions = [];
                contributions[user.ID] = contributions.GetValueOrDefault(user.ID) + credit;
                int previousGrade = guild.Progression().Grade;
                guild.ActivityTotal += credit;
                int grade = guild.Progression().Grade;
                if (grade > previousGrade)
                    AddLog(guild, "GUILD_JOURNAL_GUILD_LEVEL_CHANGED",
                        new GuildLogArgument(grade.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                return Ok(true);
            }, JsonDb.SaveGuildState);
            if (saved.Value)
                return;
        }

        JsonDb.Save();
    }
}
