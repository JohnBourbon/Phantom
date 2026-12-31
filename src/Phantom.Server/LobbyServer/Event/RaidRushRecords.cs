using Google.Protobuf;
using Phantom.Server.Database;
using Phantom.Server.Models;
using Phantom.Server.Protos.RaidRush;
using Phantom.Server.Services;

namespace Phantom.Server.LobbyServer.Event;

internal static class RaidRushRecords
{
    internal static RaidRushBossResult? FindBest(User? user, int boss, long? guildNumber = null)
    {
        if (user == null)
            return null;
        lock (user)
        {
            var best = RaidRushService.Find(user)?.BossResults.GetValueOrDefault(boss);
            return guildNumber == null || best?.GuildNumber == guildNumber ? best : null;
        }
    }

    internal static ByteString? PublicProfile(User user, GameContext context)
    {
        var account = context.Users.Find(user.ID);
        if (account == null)
            return null;
        return new NetWholeUserData
        {
            Usn = (long)user.ID,
            Nickname = account.Nickname,
            Lv = user.userPointData.UserLevel,
            Icon = user.ProfileIconId,
            IconPrism = user.ProfileIconIsPrism,
            Frame = user.ProfileFrame,
            UserTitleId = user.TitleId,
            Server = 1001
        }.ToByteString();
    }

    internal static bool IsAvailable(int managerId, int presetId) =>
        RaidRushService.AcceptsBattle(managerId) && RaidRushService.Presets.Any(preset => preset.Id == presetId);
}

[GameRequest("/raidrush/raid/get/recommendeduser")]
public sealed class RaidRushRecommendedSquads : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<RaidRushSelectionRequest>();
        _ = GetUser();
        var response = new ResGetRaidRushRaidRecommendedUser();
        if (!RaidRushRecords.IsAvailable(request.RaidRushManagerId, request.SelectionId))
            response.PeriodResult = RaidRushPeriodResult.Failure;
        else
        {
            using var context = GameContext.CreateNew();
            var leaders = JsonDb.Instance.Users.ToArray()
                .Select(user => (User: user, Best: RaidRushRecords.FindBest(user, request.SelectionId)))
                .Where(row => row.Best is { Points: > 0 } &&
                    row.Best.Results.Any(result => result.Members.Count > 0))
                .OrderByDescending(row => row.Best!.Points).ThenBy(row => row.User.ID);

            foreach (var (user, best) in leaders)
            {
                if (RaidRushRecords.PublicProfile(user, context) is not { } profile)
                    continue;
                response.RecommendedUserDataList.Add(new NetRaidRushRaidRecommendedUserData
                {
                    InfoId = (long)user.ID, RushPoint = best!.Points, UserData = profile
                });
                if (response.RecommendedUserDataList.Count == 10)
                    break;
            }
        }
        await WriteDataAsync(response);
    }
}

[GameRequest("/raidrush/raid/get/recommendeduserlog")]
public sealed class RaidRushRecommendedSquadLog : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<RaidRushRecordRequest>();
        _ = GetUser();
        var response = new ResGetRaidRushRaidLog();
        if (!RaidRushRecords.IsAvailable(request.RaidRushManagerId, request.PresetId))
            response.PeriodResult = RaidRushPeriodResult.Failure;
        else if (request.PlayerId > 0 &&
            RaidRushRecords.FindBest(JsonDb.GetUser((ulong)request.PlayerId), request.PresetId) is { Points: > 0 } best)
            response.LogList.AddRange(best.Results.Select(RaidRushLog.ToLog));
        await WriteDataAsync(response);
    }
}

[GameRequest("/raidrush/raid/get/unionmemberdata")]
public sealed class RaidRushUnionMemberRecords : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<RaidRushSelectionRequest>();
        var user = GetUser();
        var response = new ResGetRaidRushRaidUnionMemberData();
        if (!RaidRushRecords.IsAvailable(request.RaidRushManagerId, request.SelectionId))
            response.PeriodResult = RaidRushPeriodResult.Failure;
        else if (GuildService.FindMembership(user.ID) is { } guild)
        {
            using var context = GameContext.CreateNew();
            var results = guild.Members.Select(member => JsonDb.GetUser(member.UserId))
                .OfType<User>()
                .Select(member => (User: member, Points: RaidRushRecords.FindBest(member, request.SelectionId, guild.Number)?.Points ?? 0))
                .OrderByDescending(row => row.Points).ThenBy(row => row.User.ID).ToArray();
            response.TotalRushPoint = results.Sum(row => row.Points);
            for (int index = 0; index < results.Length; index++)
            {
                var (member, points) = results[index];
                if (RaidRushRecords.PublicProfile(member, context) is not { } profile)
                    continue;
                var row = new NetRaidRushRaidUnionMemberData
                {
                    Rank = points > 0 ? index + 1 : 0, RushPoint = points, UserData = profile
                };
                response.UnionMemberDataList.Add(row);
                if (member.ID == user.ID)
                    response.UserUnionMemberData = row;
            }
        }
        await WriteDataAsync(response);
    }
}

[GameRequest("/raidrush/raid/get/unionmemberbestlog")]
public sealed class RaidRushUnionMemberBestLog : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<RaidRushRecordRequest>();
        var user = GetUser();
        var guild = GuildService.FindMembership(user.ID);
        var response = new ResGetRaidRushRaidUnionMemberBestLog
        {
            CurrentGuildInfo = RaidRushService.CurrentGuild(user, guild)
        };
        if (!RaidRushRecords.IsAvailable(request.RaidRushManagerId, request.PresetId))
            response.PeriodResult = RaidRushPeriodResult.Failure;
        else if (guild == null || request.PlayerId <= 0 || !guild.Members.Any(member => member.UserId == (ulong)request.PlayerId))
            response.BestLogResult = 1; // NotInSameUnion
        else if (RaidRushRecords.FindBest(JsonDb.GetUser((ulong)request.PlayerId), request.PresetId, guild.Number) is { } best)
            response.LogList.AddRange(best.Results.Select(RaidRushLog.ToLog));
        else
            response.BestLogResult = 2; // NotParticipatedInRaid
        await WriteDataAsync(response);
    }
}
