using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Models;
using Phantom.Server.Services;

namespace Phantom.Server.LobbyServer.Guild;

internal static class ShootingRangeService
{
    private const int MaxLogs = 30;

    /// <summary>One entry per shooting range kind, as the client lists them.</summary>
    public static IEnumerable<ShootingRangeRecord> Ranges() => GameData.Instance.ShootingRangeTable.Values
        .GroupBy(r => (r.ShootingRangeType, r.ShootingRangeBattleLengthType))
        .Select(g => g.First()).OrderBy(r => r.Id);

    public static NetWholeUserData Profile(User user) => new()
    {
        Usn = (long)user.ID,
        Server = 1001,
        Nickname = UnionRaidService.NameOf(user),
        Lv = user.userPointData.UserLevel,
        Icon = user.ProfileIconId,
        IconPrism = user.ProfileIconIsPrism,
        Frame = user.ProfileFrame,
        UserTitleId = user.TitleId,
        LastActionAt = user.LastLogin.Ticks,
        TeamCombat = Phantom.Server.Utils.NetUtils.GetDisplayedTeam(user).TeamCombat,
    };

    /// <summary>Members of the user's union ranked by their best score in one range; the user alone without a union.</summary>
    public static List<(User User, long Score)> Ranking(User user, int rangeId)
    {
        var guild = GuildService.FindMembership(user.ID);
        var ids = guild?.Members.Select(m => m.UserId).ToList() ?? [user.ID];
        return ids.Select(JsonDb.GetUser).Where(u => u is not null)
            .Select(u => (u!, u!.ShootingRangeBestScores.GetValueOrDefault(rangeId)))
            .Where(x => x.Item2 > 0)
            .OrderByDescending(x => x.Item2).ToList();
    }

    public static NetShootingRangeRankingTotalData Total(User user, int rangeId)
    {
        var ranking = Ranking(user, rangeId);
        var total = new NetShootingRangeRankingTotalData
        {
            ShootingRangeId = rangeId,
            UserGuildRanking = new NetShootingRangeRankingData { User = Profile(user) },
        };
        for (int i = 0; i < ranking.Count; i++)
        {
            var entry = new NetShootingRangeRankingData { Rank = i + 1, Score = ranking[i].Score, User = Profile(ranking[i].User) };
            total.GuildRankingList.Add(entry);
            if (ranking[i].User.ID == user.ID) total.UserGuildRanking = entry;
        }
        return total;
    }

    public static void AddLog(User user, int rangeId, long score, int result)
    {
        user.ShootingRangeLogs.Insert(0, new ShootingRangeLogEntry
        {
            ShootingRangeId = rangeId, Score = score, BattleResult = result, CreatedAtTicks = DateTime.UtcNow.Ticks,
        });
        if (user.ShootingRangeLogs.Count > MaxLogs) user.ShootingRangeLogs.RemoveRange(MaxLogs, user.ShootingRangeLogs.Count - MaxLogs);
    }

    public static NetTeamData? Team(User user) =>
        user.UserTeams.TryGetValue((int)TeamType.ShootingRange, out var teams) ? teams.Teams.FirstOrDefault() : null;
}

[GameRequest("/shootingrange/v2/get")]
public class GetShootingRangeRanking : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetShootingRangeRankingV2>();
        var user = GetUser();
        var response = new ResGetShootingRangeRankingV2();
        foreach (var range in ShootingRangeService.Ranges())
            response.RankingList.Add(ShootingRangeService.Total(user, range.Id));
        await WriteDataAsync(response);
    }
}

[GameRequest("/shootingrange/v2/set")]
public class SetShootingRangeScore : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqSetShootingRangeScoreV2>();
        var user = GetUser();
        var res = new ResSetShootingRangeScoreV2();

        long before = ShootingRangeService.Ranking(user, req.ShootingRangeId)
            .FindIndex(x => x.User.ID == user.ID) + 1;
        long best = user.ShootingRangeBestScores.GetValueOrDefault(req.ShootingRangeId);
        if (req.Score > best)
        {
            user.ShootingRangeBestScores[req.ShootingRangeId] = req.Score;
            res.IsNewRecord = true;
            best = req.Score;
        }
        ShootingRangeService.AddLog(user, req.ShootingRangeId, req.Score, req.BattleResult);
        JsonDb.Save();

        res.HighestScore = best;
        res.PrevRanking = before;
        res.NextRanking = ShootingRangeService.Ranking(user, req.ShootingRangeId).FindIndex(x => x.User.ID == user.ID) + 1;
        await WriteDataAsync(res);
    }
}

[GameRequest("/shootingrange/getbattlelog")]
public class GetShootingRangeBattleLog : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetShootingRangeBattleLog>();
        var user = GetUser();
        var res = new ResGetShootingRangeBattleLog();
        var team = ShootingRangeService.Team(user);
        foreach (var log in user.ShootingRangeLogs)
        {
            var entry = new NetShootingRangeBattleLog
            {
                ShootingRangeId = log.ShootingRangeId,
                Score = log.Score,
                BattleResult = log.BattleResult,
                CreatedAt = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTime(new DateTime(log.CreatedAtTicks, DateTimeKind.Utc)),
            };
            if (team is not null) entry.UserTeam = team;
            res.BattleLogList.Add(entry);
        }
        await WriteDataAsync(res);
    }
}
