using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Ranking;

internal static class RankingFrameRewards
{
    private static readonly (Trigger Trigger, int Rank)[] Tiers =
    [
        (Trigger.AchieveRanking1st, 1),
        (Trigger.AchieveRanking5th, 5),
        (Trigger.AchieveRanking10th, 10),
    ];

    internal static (List<NetTriggerData> Progress, bool MailedReward) Update(User user, ServerRankings rankings)
    {
        var placements = rankings.GetRewardPlacements(user).ToArray();
        var progress = new List<NetTriggerData>();
        bool mailedReward = false;
        lock (user)
        {
            bool changed = false;
            foreach (var (id, rank) in placements)
            {
                if (rank >= user.RankingObjectiveRanks.GetValueOrDefault(id, int.MaxValue))
                    continue;

                user.RankingObjectiveRanks[id] = rank;
                changed = true;
            }

            foreach (var (trigger, rank) in Tiers)
            {
                int count = user.RankingObjectiveRanks.Values.Count(placement => placement > 0 && placement <= rank);
                progress.Add(new NetTriggerData { Trigger = (int)trigger, ConditionId = 0, UserValue = count });

                foreach (var milestone in GameData.Instance.TriggerTable.Values
                             .Where(row => row.Trigger == trigger && row.ConditionId == 0 &&
                                 row.ConditionValue > 0 && row.ConditionValue <= count && row.RewardId > 0)
                             .OrderBy(row => row.ConditionValue))
                {
                    if (user.MailedRankingFrameMilestones.Contains(milestone.Id))
                        continue;

                    var reward = GameData.Instance.GetRewardTableEntry(milestone.RewardId);
                    var frames = reward?.Rewards?.Where(item => item.RewardType == RewardType.Frame &&
                        GameData.Instance.userFrameTable.ContainsKey(item.RewardId)).ToArray();
                    if (frames == null || frames.Length == 0)
                        continue;

                    var missing = frames.Where(item => !user.FrameList.Contains(item.RewardId) &&
                        !user.MailDatas.Values.Any(mail => mail.Items.Any(attachment =>
                            attachment.RewardType == (int)RewardType.Frame && attachment.RewardId == item.RewardId))).ToArray();
                    if (missing.Length != 0)
                    {
                        var now = DateTime.Now;
                        long serial;
                        do { serial = User.GenerateMsn(); } while (user.MailDatas.ContainsKey(serial));
                        NetUserMailData mail = new()
                        {
                            Msn = serial, CreatedAt = now.Ticks, HasReward = true, Type = 1, Period = 365,
                            Title = new() { IsPlain = true, Str = "Ranking Reward" },
                            Text = new() { IsPlain = true, Str = $"Reached top {rank} in {milestone.ConditionValue} ranking objectives." },
                        };
                        foreach (var item in missing)
                            mail.Items.Add(new NetMailRewardItem
                            {
                                RewardId = item.RewardId, RewardType = (int)item.RewardType,
                                RewardValue = item.RewardValue, ExpiredAt = now.AddDays(365).Ticks,
                            });

                        user.MailDatas.Add(serial, mail);
                        user.AddBadge(BadgeContents.Mailbox, serial.ToString());
                        mailedReward = true;
                    }

                    user.MailedRankingFrameMilestones.Add(milestone.Id);
                    changed = true;
                }
            }

            if (changed)
                JsonDb.Save();
        }
        return (progress, mailedReward);
    }
}
