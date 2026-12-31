using System.Text.Json;
using Phantom.Server.Database;
using Phantom.Server.Models;

namespace Phantom.Server.Services;

internal static partial class GuildService
{
    private const string StateKey = "guilds";
    private const int ApplicationLimit = 30;
    private const int FirstUnionNumber = 1000;
    private const int LastUnionNumber = 9999;
    private static readonly object StateLock = new();

    public static GuildSummary[] Search(string? query) => Read(guilds => guilds
        .Where(guild => string.IsNullOrWhiteSpace(query) ||
            guild.Name.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase))
        .OrderBy(guild => guild.Name, StringComparer.OrdinalIgnoreCase)
        .Take(50).Select(guild => guild.Summary()).ToArray());

    public static GuildResult<GuildDetails> Get(Guid id, ulong viewer) => Read(guilds =>
    {
        var guild = guilds.Find(guild => guild.Id == id);
        return guild is null ? Fail<GuildDetails>(404, "guild_not_found") : Ok(guild.Details(CanModerate(guild, viewer)));
    });

    public static GuildDetails? FindMembership(ulong userId) => Read(guilds =>
        guilds.Find(guild => guild.Members.ContainsKey(userId))?.Details(false));

    internal static GuildDetails[] GetRaidRushGuilds() => Read(guilds =>
        guilds.Select(guild => guild.Details(false)).ToArray());

    public static Dictionary<ulong, string> MemberNames() => Read(guilds => guilds
        .SelectMany(guild => guild.Members.Keys.Select(id => (id, guild.Name)))
        .ToDictionary(entry => entry.id, entry => entry.Name));

    public static GuildDetails? FindByNumber(long number) => number <= 0 ? null : Read(guilds =>
        ByNumber(guilds, number)?.Details(false));

    public static GuildResult<GuildDetails> Create(ulong actor, string? name, GuildAdmission admission,
        int emblem = 0, string locale = "") =>
        Change<GuildDetails>((db, guilds) =>
        {
            name = name?.Trim();
            if (name is null || name.Length is < 3 or > 40 || name.Any(char.IsControl) || !Enum.IsDefined(admission))
                return Fail<GuildDetails>(400, "invalid_guild_settings");
            if (emblem < 0 || locale.Length > 32 || locale.Any(char.IsControl))
                return Fail<GuildDetails>(400, "invalid_guild_settings");
            if (!db.Users.Any(user => user.ID == actor))
                return Fail<GuildDetails>(404, "user_not_found");
            if (HasGuild(guilds, actor))
                return Fail<GuildDetails>(409, "already_in_guild");
            if (guilds.Any(guild => string.Equals(guild.Name, name, StringComparison.OrdinalIgnoreCase)))
                return Fail<GuildDetails>(409, "name_taken");

            var numbers = UsedUnionNumbers(db, guilds);
            int number = AvailableUnionNumber(numbers);
            if (number == 0)
                return Fail<GuildDetails>(409, "union_id_capacity");
            numbers.Add(number);
            SaveUsedUnionNumbers(db, numbers);

            var guild = new GuildRecord { Id = Guid.NewGuid(), Number = number, Name = name, Admission = admission, Emblem = emblem, Locale = locale };
            guilds.Add(guild);
            AddMember(guilds, guild, actor, GuildRole.Leader);
            AddLog(guild, "GUILD_JOURNAL_GUILD_CREATE", new GuildLogArgument(PlayerName(db, actor)));
            return new(201, guild.Details(true));
        });

    public static GuildResult<string> Join(Guid id, ulong actor) => WithGuild<string>(id, (db, guilds, guild) =>
    {
        if (!db.Users.Any(user => user.ID == actor))
            return Fail<string>(404, "user_not_found");
        if (HasGuild(guilds, actor))
            return Fail<string>(409, "already_in_guild");
        if (guild.Admission == GuildAdmission.Closed)
            return Fail<string>(403, "admission_closed");
        if (guild.JoinLevel > 0 && GetLevel(actor) < guild.JoinLevel)
            return Fail<string>(403, "invalid_level");
        if (guild.Members.Count >= guild.Progression().MemberLimit)
            return Fail<string>(409, "guild_full");
        if (guild.Admission == GuildAdmission.Open)
        {
            AddMember(guilds, guild, actor, GuildRole.Member, db.Users.Find(actor)?.Nickname);
            return Ok("joined");
        }

        if (guild.Applications.ContainsKey(actor))
            return Fail<string>(409, "already_requested");
        if (guild.Applications.Count >= ApplicationLimit)
            return Fail<string>(409, "application_limit_reached");
        guild.Applications.Add(actor, new(actor, DateTimeOffset.UtcNow));
        return Ok("pending");
    });

    public static GuildResult<string> Cancel(Guid id, ulong actor) => WithGuild<string>(id, (_, _, guild) =>
        guild.Applications.Remove(actor) ? Ok("cancelled") : Fail<string>(404, "application_not_found"));

    public static GuildResult<string> Review(Guid id, ulong actor, ulong applicant, bool accept) =>
        WithGuild<string>(id, (db, guilds, guild) =>
        {
            if (!CanModerate(guild, actor))
                return Fail<string>(403, "insufficient_role");
            if (!guild.Applications.ContainsKey(applicant))
                return Fail<string>(404, "application_not_found");
            if (!accept)
            {
                guild.Applications.Remove(applicant);
                return Ok("declined");
            }
            if (guild.Admission == GuildAdmission.Closed)
                return Fail<string>(403, "admission_closed");
            if (guild.Members.Count >= guild.Progression().MemberLimit)
                return Fail<string>(409, "guild_full");
            if (HasGuild(guilds, applicant))
                return Fail<string>(409, "already_in_guild");
            if (guild.JoinLevel > 0 && GetLevel(applicant) < guild.JoinLevel)
                return Fail<string>(403, "invalid_level");
            if (!db.Users.Any(user => user.ID == applicant))
                return Fail<string>(404, "user_not_found");
            AddMember(guilds, guild, applicant, GuildRole.Member, db.Users.Find(applicant)?.Nickname);
            return Ok("accepted");
        });

    public static GuildResult<string> Leave(Guid id, ulong actor) => WithGuild<string>(id, (db, guilds, guild) =>
    {
        if (!guild.Members.TryGetValue(actor, out var member))
            return Fail<string>(404, "member_not_found");
        if (member.Role == GuildRole.Leader && guild.Members.Count > 1)
            return Fail<string>(409, "transfer_leadership_first");
        guild.Members.Remove(actor);
        if (guild.Members.Count == 0)
            guilds.Remove(guild);
        else
            AddLog(guild, "GUILD_JOURNAL_QUIT", new GuildLogArgument(PlayerName(db, actor)));
        return Ok("left");
    });

    public static GuildResult<string> RemoveMember(Guid id, ulong actor, ulong target) =>
        WithGuild<string>(id, (db, _, guild) =>
        {
            if (!CanModerate(guild, actor) || actor == target)
                return Fail<string>(403, "insufficient_role");
            if (!guild.Members.TryGetValue(target, out var member))
                return Fail<string>(404, "member_not_found");
            if (guild.Members[actor].Role <= member.Role)
                return Fail<string>(403, "insufficient_role");
            RemoveAndLog(db, guild, actor, target);
            return Ok("removed");
        });

    public static GuildResult<string> SetRole(Guid id, ulong actor, ulong target, GuildRole role) =>
        WithGuild<string>(id, (db, _, guild) =>
        {
            if (!IsLeader(guild, actor) || actor == target)
                return Fail<string>(403, "insufficient_role");
            if (!Enum.IsDefined(role))
                return Fail<string>(400, "invalid_role");
            if (!guild.Members.TryGetValue(target, out var member))
                return Fail<string>(404, "member_not_found");
            if (role == GuildRole.Leader)
                guild.Members[actor] = guild.Members[actor] with { Role = GuildRole.Member };
            guild.Members[target] = member with { Role = role };
            LogRoleChange(db, guild, actor, target, member.Role, role);
            return Ok("updated");
        });

    public static GuildResult<string> SetAdmission(Guid id, ulong actor, GuildAdmission admission) =>
        WithGuild<string>(id, (_, _, guild) =>
        {
            if (!IsLeader(guild, actor))
                return Fail<string>(403, "insufficient_role");
            if (!Enum.IsDefined(admission))
                return Fail<string>(400, "invalid_admission");
            guild.Admission = admission;
            return Ok("updated");
        });

    private static bool IsLeader(GuildRecord guild, ulong actor) =>
        guild.Members.TryGetValue(actor, out var member) && member.Role == GuildRole.Leader;

    private static bool CanModerate(GuildRecord guild, ulong actor) =>
        guild.Members.TryGetValue(actor, out var member) && member.Role >= GuildRole.Officer;

    private static bool HasGuild(List<GuildRecord> guilds, ulong user) =>
        guilds.Any(guild => guild.Members.ContainsKey(user));

    private static void AddMember(List<GuildRecord> guilds, GuildRecord guild, ulong user, GuildRole role,
        string? nickname = null)
    {
        guild.Members.Add(user, new(user, role, DateTimeOffset.UtcNow));
        foreach (var candidate in guilds)
            candidate.Applications.Remove(user);
        if (!string.IsNullOrEmpty(nickname))
            AddLog(guild, "GUILD_JOURNAL_JOIN", new GuildLogArgument(nickname));
    }

    private static GuildResult<T> WithGuild<T>(Guid id, Func<GameContext, List<GuildRecord>, GuildRecord, GuildResult<T>> operation) =>
        Change<T>((db, guilds) =>
        {
            var guild = guilds.Find(guild => guild.Id == id);
            return guild is null ? Fail<T>(404, "guild_not_found") : operation(db, guilds, guild);
        });

    private static T Read<T>(Func<List<GuildRecord>, T> read)
    {
        lock (StateLock)
        {
            using var db = GameContext.CreateNew();
            return read(LoadAndMigrate(db));
        }
    }

    private static GuildResult<T> Change<T>(Func<GameContext, List<GuildRecord>, GuildResult<T>> change,
        Action<GameContext>? save = null)
    {
        lock (StateLock)
        {
            return JsonDb.ReadFriends(db =>
            {
                var guilds = LoadAndMigrate(db);
                var row = db.ServerState.Find(StateKey);
                var result = change(db, guilds);
                if (result.Status >= 400)
                    return result;

                if (row is null)
                {
                    row = new() { Key = StateKey };
                    db.ServerState.Add(row);
                }
                row.Value = JsonSerializer.Serialize(guilds);
                row.UpdatedAt = DateTime.UtcNow;
                if (save is null)
                    db.SaveChanges();
                else
                    save(db);
                return result;
            });
        }
    }

    private static int AvailableUnionNumber(HashSet<int> taken) =>
        Enumerable.Range(FirstUnionNumber, LastUnionNumber - FirstUnionNumber + 1)
            .FirstOrDefault(number => !taken.Contains(number));

    private const string UsedNumbersKey = "guilds.used-numbers";

    private static HashSet<int> UsedUnionNumbers(GameContext db, List<GuildRecord> guilds)
    {
        var row = db.ServerState.Find(UsedNumbersKey);
        var used = row is null ? new HashSet<int>() : JsonSerializer.Deserialize<HashSet<int>>(row.Value) ?? [];
        used.UnionWith(guilds.Where(guild => guild.Number > 0).Select(guild => guild.Number));
        return used;
    }

    private static void SaveUsedUnionNumbers(GameContext db, HashSet<int> numbers)
    {
        var row = db.ServerState.Find(UsedNumbersKey);
        if (row is null)
        {
            row = new() { Key = UsedNumbersKey };
            db.ServerState.Add(row);
        }
        row.Value = JsonSerializer.Serialize(numbers);
        row.UpdatedAt = DateTime.UtcNow;
    }

    private static List<GuildRecord> LoadAndMigrate(GameContext db)
    {
        var row = db.ServerState.Find(StateKey);
        var guilds = Load(row);
        if (row is null || guilds.All(guild => guild.Number != 0))
            return guilds;

        var numbers = UsedUnionNumbers(db, guilds);
        foreach (var guild in guilds.Where(guild => guild.Number == 0).OrderBy(guild => guild.Id))
        {
            int number = AvailableUnionNumber(numbers);
            if (number == 0)
                throw new InvalidDataException("Not enough four-digit numbers to migrate existing Unions.");
            guild.Number = number;
            numbers.Add(number);
        }

        row.Value = JsonSerializer.Serialize(guilds);
        row.UpdatedAt = DateTime.UtcNow;
        SaveUsedUnionNumbers(db, numbers);
        db.SaveChanges();
        return guilds;
    }

    private static List<GuildRecord> Load(ServerStateEntry? row) => row is null
        ? []
        : JsonSerializer.Deserialize<List<GuildRecord>>(row.Value)
            ?? throw new InvalidDataException("Guild state is missing from its database row.");

    private static GuildResult<T> Ok<T>(T value) => new(200, value);
    private static GuildResult<T> Fail<T>(int status, string error) => new(status, Error: error);
}
