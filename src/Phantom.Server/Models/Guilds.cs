using System.Buffers.Binary;

namespace Phantom.Server.Models;

public enum GuildAdmission { Open, Approval, Closed }
public enum GuildRole { Member, Officer, Leader }

public sealed record GuildSummary(Guid Id, string Name, GuildAdmission Admission, int MemberCount);
public sealed record GuildMember(ulong UserId, GuildRole Role, DateTimeOffset JoinedAt, DateTime? MailSentAt = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public int ActivityDaily { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public int ActivityRecent { get; init; }
}
public sealed record GuildApplication(ulong UserId, DateTimeOffset RequestedAt);
public sealed record GuildDetails(GuildSummary Guild, GuildMember[] Members, GuildApplication[] Applications,
    long Number, int Emblem, string Locale, string Notice, string Description, int JoinLevel,
    int ActivityTotal, int ActivityDaily, int ActivityRecent, int Grade, int Experience, int MemberLimit);

internal sealed record GuildChatMessage(string Id, ulong Sender, string Text, long CreatedAt, bool Deleted = false);
internal sealed record GuildLogArgument(string Value, bool IsLocaleKey = false);
internal sealed record GuildLogEntry(long Sequence, string Key, string Player, long CreatedAt,
    GuildLogArgument[]? Arguments = null);

internal sealed class GuildRecord
{
    public Guid Id { get; init; }
    public int Number { get; set; }
    public int ActivityTotal { get; set; }
    public Dictionary<DateOnly, Dictionary<ulong, int>> ActivityByDay { get; init; } = [];
    public string Name { get; set; } = "";
    public int Emblem { get; set; }
    public string Locale { get; set; } = "";
    public string Notice { get; set; } = "";
    public string Description { get; set; } = "";
    public int JoinLevel { get; set; }
    public List<GuildChatMessage> Chat { get; init; } = [];
    public List<GuildLogEntry> Logs { get; init; } = [];
    public GuildAdmission Admission { get; set; }
    public Dictionary<ulong, GuildMember> Members { get; init; } = [];
    public Dictionary<ulong, GuildApplication> Applications { get; init; } = [];

    public GuildSummary Summary() => new(Id, Name, Admission, Members.Count);

    public long LegacyNumber => BinaryPrimitives.ReadInt64LittleEndian(Id.ToByteArray()) & long.MaxValue;

    public (int Grade, int Experience, int MemberLimit) Progression()
    {
        var levels = Data.GameData.Instance?.GuildTable;
        if (levels is null || !levels.TryGetValue(1, out var level))
            return (1, Math.Max(0, ActivityTotal), 20);

        int experience = Math.Max(0, ActivityTotal);
        while (level.Exp > 0 && experience >= level.Exp &&
               levels.TryGetValue(level.Grade + 1, out var next))
        {
            experience -= level.Exp;
            level = next;
        }
        return (level.Grade, experience, level.MaxMemberCount);
    }

    public GuildDetails Details(bool includeApplications)
    {
        var progression = Progression();
        var today = User.GetDailyMissionDay(DateTime.UtcNow);
        var daily = ActivityByDay.GetValueOrDefault(today);
        var weekStart = User.GetDailyMissionDay(User.GetWeeklyMissionResetTime(DateTime.UtcNow));
        var recent = ActivityByDay.Where(day => day.Key >= weekStart && day.Key <= today)
            .Select(day => day.Value).ToArray();
        var members = Members.Values.OrderByDescending(member => member.Role)
            .ThenBy(member => member.JoinedAt)
            .Select(member => member with
            {
                ActivityDaily = daily?.GetValueOrDefault(member.UserId) ?? 0,
                ActivityRecent = recent.Sum(day => day.GetValueOrDefault(member.UserId))
            }).ToArray();
        return new(Summary(), members,
            includeApplications ? Applications.Values.OrderBy(request => request.RequestedAt).ToArray() : [],
            Number, Emblem, Locale, Notice, Description, JoinLevel, ActivityTotal,
            daily?.Values.Sum() ?? 0, recent.Sum(day => day.Values.Sum()),
            progression.Grade, progression.Experience, progression.MemberLimit);
    }
}

internal sealed record GuildResult<T>(int Status, T? Value = default, string? Error = null);
