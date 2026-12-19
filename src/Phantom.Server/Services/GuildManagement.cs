using Phantom.Server.Database;
using Phantom.Server.Models;

namespace Phantom.Server.Services;

internal static partial class GuildService
{
    private const int HistoryLimit = 200;

    private static int GetLevel(ulong user) => JsonDb.GetUser(user)?.userPointData.UserLevel ?? 0;

    public static GuildDetails[] Discover(string query) => Read(guilds => guilds
        .Where(guild => string.IsNullOrWhiteSpace(query) ||
            guild.Name.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase) ||
            guild.Number.ToString() == query.Trim())
        .OrderBy(guild => guild.Name, StringComparer.OrdinalIgnoreCase)
        .Take(50).Select(guild => guild.Details(false)).ToArray());

    private static GuildRecord? ByNumber(List<GuildRecord> guilds, long number) =>
        guilds.Find(guild => guild.Number == number) ??
        guilds.Find(guild => guild.LegacyNumber == number);

    public static GuildResult<string> ChangeManager(long number, ulong actor, ulong target) =>
        Change<string>((db, guilds) =>
        {
            var guild = ByNumber(guilds, number);
            if (ManagementError(guild, actor, leaderOnly: true) is { } error)
                return Fail<string>(403, error);
            if (actor == target || !guild!.Members.TryGetValue(target, out var member))
                return Fail<string>(404, "member_not_found");
            var role = member.Role == GuildRole.Officer ? GuildRole.Member : GuildRole.Officer;
            guild.Members[target] = member with { Role = role };
            LogRoleChange(db, guild, actor, target, member.Role, role);
            return Ok("updated");
        });

    public static GuildResult<string> TransferLeadership(long number, ulong actor, ulong target) =>
        Change<string>((db, guilds) =>
        {
            var guild = ByNumber(guilds, number);
            if (ManagementError(guild, actor, leaderOnly: true) is { } error)
                return Fail<string>(403, error);
            if (actor == target || !guild!.Members.TryGetValue(target, out var member))
                return Fail<string>(404, "member_not_found");
            guild.Members[actor] = guild.Members[actor] with { Role = GuildRole.Member };
            guild.Members[target] = member with { Role = GuildRole.Leader };
            LogRoleChange(db, guild, actor, target, member.Role, GuildRole.Leader);
            return Ok("updated");
        });

    public static GuildResult<string> KickMember(long number, ulong actor, ulong target) =>
        Change<string>((db, guilds) =>
        {
            var guild = ByNumber(guilds, number);
            if (ManagementError(guild, actor) is { } error)
                return Fail<string>(403, error);
            if (!guild!.Members.TryGetValue(target, out var member))
                return Fail<string>(404, "member_not_found");
            if (actor == target || guild.Members[actor].Role <= member.Role)
                return Fail<string>(403, "insufficient_role");
            RemoveAndLog(db, guild, actor, target);
            return Ok("removed");
        });

    private static string? ManagementError(GuildRecord? guild, ulong actor, bool leaderOnly = false)
    {
        if (guild is null || !guild.Members.ContainsKey(actor))
            return "not_member";
        return (leaderOnly ? IsLeader(guild, actor) : CanModerate(guild, actor)) ? null : "insufficient_role";
    }

    private static bool ValidText(string text, int maximum) =>
        text.Length <= maximum && text.All(ch => !char.IsControl(ch) || ch is '\r' or '\n' or '\t');

    private static GuildResult<bool> Manage(long number, ulong actor, Action<GuildRecord> update,
        bool leaderOnly = false) => Change<bool>((_, guilds) =>
    {
        var guild = ByNumber(guilds, number);
        if (ManagementError(guild, actor, leaderOnly) is { } error)
            return Fail<bool>(403, error);
        update(guild!);
        return Ok(true);
    });

    public static GuildResult<bool> UpdateNotice(long number, ulong actor, string notice) =>
        ValidText(notice, 45) ? Manage(number, actor, guild => guild.Notice = notice)
            : Fail<bool>(400, "invalid_text");

    public static GuildResult<bool> UpdateSettings(long number, ulong actor, string description,
        int emblem, string locale, GuildAdmission admission, int level)
    {
        if (!ValidText(description, 30) || emblem < 0 || level < 0 || !Enum.IsDefined(admission) ||
            locale.Length > 32 || locale.Any(char.IsControl))
            return Fail<bool>(400, "invalid_settings");

        return Manage(number, actor, guild =>
        {
            guild.Description = description;
            guild.Emblem = emblem;
            guild.Locale = locale;
            guild.Admission = admission;
            guild.JoinLevel = level;
        });
    }

    public static GuildResult<bool> Rename(long number, ulong actor, string name) => Change<bool>((_, guilds) =>
    {
        var guild = ByNumber(guilds, number);
        if (ManagementError(guild, actor, leaderOnly: true) is { } error)
            return Fail<bool>(403, error);
        name = name.Trim();
        if (name.Length is < 2 or > 8 || name.Any(char.IsControl))
            return Fail<bool>(400, "invalid_name");
        if (guilds.Any(other => other != guild && string.Equals(other.Name, name, StringComparison.OrdinalIgnoreCase)))
            return Fail<bool>(409, "name_taken");
        guild!.Name = name;
        return Ok(true);
    });

    public static GuildResult<long> Disband(long number, ulong actor) => Change<long>((db, guilds) =>
    {
        var guild = ByNumber(guilds, number);
        if (ManagementError(guild, actor, leaderOnly: true) is { } error)
            return Fail<long>(403, error);
        if (guild!.Members.Count > 1)
            return Fail<long>(409, "active_member_left");
        SaveUsedUnionNumbers(db, UsedUnionNumbers(db, guilds));
        guilds.Remove(guild);
        return Ok(DateTime.UtcNow.Ticks);
    });

    public static GuildResult<GuildDetails> GetApplications(long number, ulong actor) => Read(guilds =>
    {
        var guild = ByNumber(guilds, number);
        return ManagementError(guild, actor) is { } error
            ? Fail<GuildDetails>(403, error)
            : Ok(guild!.Details(true));
    });

    public static GuildResult<bool> ReviewAll(long number, ulong actor, bool accept) => Change<bool>((db, guilds) =>
    {
        var guild = ByNumber(guilds, number);
        if (ManagementError(guild, actor) is { } error)
            return Fail<bool>(403, error);
        if (!accept)
        {
            guild!.Applications.Clear();
            return Ok(true);
        }
        if (guild!.Admission == GuildAdmission.Closed)
            return Fail<bool>(403, "admission_closed");

        foreach (var request in guild.Applications.Values.OrderBy(x => x.RequestedAt).ToArray())
        {
            if (guild.Members.Count >= guild.Progression().MemberLimit)
                break;
            if (!HasGuild(guilds, request.UserId) && GetLevel(request.UserId) >= guild.JoinLevel &&
                db.Users.Any(account => account.ID == request.UserId))
                AddMember(guilds, guild, request.UserId, GuildRole.Member, db.Users.Find(request.UserId)?.Nickname);
        }
        return Ok(true);
    });

    public static GuildResult<GuildLogEntry[]> GetLogs(long number, ulong actor) => Read(guilds =>
    {
        var guild = ByNumber(guilds, number);
        return guild is not null && guild.Members.ContainsKey(actor)
            ? Ok(guild.Logs.ToArray()) : Fail<GuildLogEntry[]>(404, "not_member");
    });

    public static GuildResult<(GuildDetails Guild, GuildChatMessage[] Messages)> GetChat(ulong actor, string cursor) =>
        Read(guilds =>
        {
            var guild = guilds.Find(g => g.Members.ContainsKey(actor));
            if (guild is null)
                return Fail<(GuildDetails, GuildChatMessage[])>(404, "not_member");

            var after = guild.Chat.FindIndex(message => message.Id == cursor) + 1;
            return Ok((guild.Details(false), guild.Chat.Where((message, index) =>
                index >= after || message.Deleted).ToArray()));
        });

    public static GuildResult<bool> SendChat(ulong actor, string message) => Change<bool>((_, guilds) =>
    {
        var guild = guilds.Find(g => g.Members.ContainsKey(actor));
        if (guild is null)
            return Fail<bool>(404, "not_member");
        if (string.IsNullOrWhiteSpace(message) || !ValidText(message, 512))
            return Fail<bool>(400, "invalid_text");
        guild.Chat.Add(new(Guid.NewGuid().ToString("N"), actor, message, DateTime.UtcNow.Ticks));
        if (guild.Chat.Count > HistoryLimit)
            guild.Chat.RemoveAt(0);
        return Ok(true);
    });

    public static GuildResult<bool> DeleteChat(ulong actor, string messageId) => Change<bool>((_, guilds) =>
    {
        var guild = guilds.Find(g => g.Members.ContainsKey(actor));
        if (guild is null)
            return Fail<bool>(404, "not_member");
        var index = guild.Chat.FindIndex(message => message.Id == messageId);
        if (index < 0 || (guild.Chat[index].Sender != actor && !CanModerate(guild, actor)))
            return Fail<bool>(403, "insufficient_role");
        guild.Chat[index] = guild.Chat[index] with { Deleted = true, Text = "" };
        return Ok(true);
    });
}
