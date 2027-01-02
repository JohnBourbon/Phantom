using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.LobbyServer.Event;
using Phantom.Server.LobbyServer.PartyMatch;

namespace Phantom.Server.Services;

internal sealed class CoopRankingSettlement(ILogger<CoopRankingSettlement> logger) : BackgroundService
{
    private static readonly object RankingLock = new();
    private const int MailDays = 30;

    internal static void RecordScore(User user, int eventId, long damage)
    {
        if (damage <= 0 || MultiRaidHelper.RaidForEvent(eventId) is not { RankConditionRewardGroup: > 0 } ||
            EventHelper.GetCurrentCoopEvent(GameData.Instance.eventManagers.Values)?.Id != eventId)
            return;

        lock (RankingLock)
        lock (user)
        {
            long week = User.GetWeeklyMissionResetTime(DateTime.UtcNow).Ticks;
            var events = user.CoopWeeklyScores.GetOrAdd(week, _ => new());
            var score = events.GetOrAdd(eventId, _ => new());
            if (score.Damage >= damage)
                return;

            score.Damage = damage;
            JsonDb.Save();
        }
    }

    internal static (User User, long Damage)[] CurrentRanking(int eventId)
    {
        lock (RankingLock)
            return Rank(JsonDb.Instance.Users, User.GetWeeklyMissionResetTime(DateTime.UtcNow).Ticks, eventId)
                .Select(x => (x.User, x.Score.Damage)).ToArray();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        do
        {
            try
            {
                SettleClosedWeeks(DateTime.UtcNow);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Could not settle the weekly Coordinated Operation rankings.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private void SettleClosedWeeks(DateTime now)
    {
        lock (RankingLock)
        {
            long currentWeek = User.GetWeeklyMissionResetTime(now).Ticks;
            var users = JsonDb.Instance.Users.ToArray();
            var closedEvents = users.SelectMany(u => u.CoopWeeklyScores)
                .Where(week => week.Key < currentWeek)
                .SelectMany(week => week.Value.Keys.Select(eventId => (Week: week.Key, EventId: eventId)))
                .Distinct().OrderBy(x => x.Week).ThenBy(x => x.EventId).ToArray();

            foreach (var (week, eventId) in closedEvents)
            {
                var ranking = Rank(users, week, eventId);
                if (!FreezePlacements(eventId, ranking))
                    continue;

                int sent = 0;

                foreach (var (user, score) in ranking)
                {
                    if (score.RewardMailed || score.Placement is not { } placement)
                        continue;

                    if (!GameData.Instance.RewardDataRecords.TryGetValue(placement.RewardId, out var reward))
                    {
                        logger.LogWarning("Missing catalog reward {RewardId} for Co-op event {EventId}, rank {Rank}.",
                            placement.RewardId, eventId, placement.Rank);
                        continue;
                    }

                    var mail = CreateMail(now, placement.Rank, placement.Participants, reward);
                    if (mail.Items.Count == 0)
                        continue;

                    JsonDb.SaveCoopRankingMail(user, score, mail);
                    sent++;
                }

                // Keep the original ranking intact until every placement has been delivered.
                if (ranking.All(x => x.Score.RewardMailed))
                {
                    foreach (var (user, _) in ranking)
                    {
                        var events = user.CoopWeeklyScores[week];
                        events.TryRemove(eventId, out _);
                        if (events.Count == 0)
                            user.CoopWeeklyScores.TryRemove(week, out _);
                    }
                    JsonDb.Save();
                }

                if (sent > 0)
                    logger.LogInformation("Mailed {Count} ranking rewards for Co-op event {EventId}, week {Week}.",
                        sent, eventId, new DateTime(week, DateTimeKind.Utc));
            }
        }
    }

    private bool FreezePlacements(int eventId, (User User, CoopWeeklyScore Score)[] ranking)
    {
        if (ranking.All(x => x.Score.Placement != null))
            return true;

        if (MultiRaidHelper.RaidForEvent(eventId) is not { RankConditionRewardGroup: > 0 } raid)
        {
            logger.LogWarning("Missing ranking reward group for Co-op event {EventId}.", eventId);
            return false;
        }

        var placements = new List<(CoopWeeklyScore Score, CoopWeeklyPlacement Placement)>();
        for (int i = 0; i < ranking.Length; i++)
        {
            var score = ranking[i].Score;
            if (score.Placement != null)
                continue;

            int rank = i + 1;
            int rewardId = RewardForRank(raid.RankConditionRewardGroup, rank, ranking.Length);
            if (!GameData.Instance.RewardDataRecords.ContainsKey(rewardId))
            {
                logger.LogWarning("Missing ranking reward for Co-op event {EventId}, rank {Rank}.", eventId, rank);
                return false;
            }

            placements.Add((score, new CoopWeeklyPlacement(rank, ranking.Length, rewardId)));
        }

        JsonDb.SaveCoopRankingPlacements(placements);
        return true;
    }

    private static (User User, CoopWeeklyScore Score)[] Rank(IEnumerable<User> users, long week, int eventId) =>
        users.Select(user => (User: user, Score: user.CoopWeeklyScores.GetValueOrDefault(week)?.GetValueOrDefault(eventId)))
            .Where(x => x.Score is { Damage: > 0 })
            .Select(x => (x.User, Score: x.Score!))
            .OrderByDescending(x => x.Score.Damage)
            .ThenBy(x => x.User.ID)
            .ToArray();

    private static int RewardForRank(int group, int rank, int total)
    {
        decimal proportion = 10000m * rank / total;
        return GameData.Instance.ConditionRewards.Values
            .Where(x => x.Group == group && (x.Type switch
            {
                RewardConditionType.Rank => rank >= x.ValueMin && rank <= x.ValueMax,
                RewardConditionType.RankPercent => proportion >= x.ValueMin && proportion <= x.ValueMax,
                _ => false
            }))
            .OrderBy(x => x.Priority).ThenBy(x => x.Id)
            .Select(x => x.RewardId)
            .FirstOrDefault();
    }

    private static NetUserMailData CreateMail(DateTime now, int rank, int total, RewardRecord reward)
    {
        var mailTime = now.ToLocalTime();
        var mail = new NetUserMailData
        {
            Sender = 1,
            Type = 1,
            CreatedAt = mailTime.Ticks,
            Period = MailDays,
            Title = new LocaleableText { IsPlain = true, Str = "Coordinated Operation Ranking Reward" },
            Text = new LocaleableText { IsPlain = true, Str = $"Your weekly rank: {rank} of {total}." },
            HasReward = true
        };
        foreach (var item in reward.Rewards)
            if (item.RewardType != RewardType.None && item.RewardValue > 0 && item.RewardPercent == 1000000)
                mail.Items.Add(new NetMailRewardItem
                {
                    RewardId = item.RewardId,
                    RewardType = (int)item.RewardType,
                    RewardValue = item.RewardValue,
                    ExpiredAt = mailTime.AddDays(MailDays).Ticks
                });
        return mail;
    }
}
