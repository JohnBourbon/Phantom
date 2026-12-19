using Phantom.Server.Database;
using Phantom.Server.Models;

namespace Phantom.Server.Services;

internal static partial class GuildService
{
    private static string PlayerName(GameContext db, ulong userId) =>
        db.Users.Find(userId)?.Nickname ?? userId.ToString();

    private static void AddLog(GuildRecord guild, string key, params GuildLogArgument[] arguments)
    {
        long sequence = (guild.Logs.LastOrDefault()?.Sequence ?? 0) + 1;
        guild.Logs.Add(new(sequence, key, "", DateTime.UtcNow.Ticks, arguments));
        if (guild.Logs.Count > HistoryLimit)
            guild.Logs.RemoveAt(0);
    }

    private static void RemoveAndLog(GameContext db, GuildRecord guild, ulong actor, ulong target)
    {
        guild.Members.Remove(target);
        AddLog(guild, "GUILD_JOURNAL_KICK", new GuildLogArgument(PlayerName(db, actor)),
            new GuildLogArgument(PlayerName(db, target)));
    }

    private static void LogRoleChange(GameContext db, GuildRecord guild, ulong actor, ulong target,
        GuildRole previous, GuildRole current)
    {
        if (previous == current)
            return;

        var targetName = new GuildLogArgument(PlayerName(db, target));
        if (current == GuildRole.Leader)
        {
            AddLog(guild, "GUILD_JOURNAL_CHANGEMASTER", targetName);
            return;
        }

        AddLog(guild, "GUILD_JOURNAL_CHANGEMANAGER", new GuildLogArgument(PlayerName(db, actor)),
            targetName, RoleArgument(previous), RoleArgument(current));
    }

    private static GuildLogArgument RoleArgument(GuildRole role) => new(role switch
    {
        GuildRole.Leader => "GUILD_MASTER",
        GuildRole.Officer => "GUILD_MANAGER",
        _ => "GUILD_MEMBER"
    }, IsLocaleKey: true);
}
