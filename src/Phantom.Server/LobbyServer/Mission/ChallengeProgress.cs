using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Mission;

internal static class ChallengeProgress
{
    internal const int DailyPackageListId = 300109;
    internal const int NewCommanderBannerId = 4;
    internal const Trigger RookieChallengeCredit = (Trigger)(-1_000_000_039);
    internal const Trigger SocialChallengeCredit = (Trigger)(-1_000_000_120);

    internal static void Sync(User user, GameContext context)
    {
        lock (user)
        {
            ReportMaximum(Trigger.UserLevel, user.userPointData.UserLevel);
            ReportMaximum(Trigger.CharacterGradeMax, user.Characters.Select(character => character.Grade).DefaultIfEmpty().Max());
            ReportMaximum(Trigger.CharacterAttractiveLevelMax, user.BondInfo.Select(bond => bond.Lv).DefaultIfEmpty().Max());
            if (user.GachaBannerMaxPulls.GetValueOrDefault(NewCommanderBannerId) > 0)
                ReportMaximum(Trigger.FirstPaidGachaLegacy, 1);
            int savedPackageCount = user.CashShopPackagePurchases.GetValueOrDefault(DailyPackageListId)?.Count ?? 0;
            long recordedPackages = context.Triggers.Where(row => row.UserId == user.ID &&
                row.Type == Trigger.BuyPackageListTid300109Check).Sum(row => (long)row.Value);
            if (recordedPackages < savedPackageCount)
                user.AddTrigger(Trigger.BuyPackageListTid300109Check, (int)(savedPackageCount - recordedPackages));

            var data = GameData.Instance;
            int savedCoreLevels = user.Characters.Sum(character =>
                data.CharacterTable.TryGetValue(character.Tid, out var record) &&
                data.GradeCoreTable.TryGetValue(record.GradeCoreId, out var grade) ? grade.Core : 0);
            long recordedCoreLevels = context.Triggers.Where(row => row.UserId == user.ID &&
                row.Type == Trigger.CharacterCore && row.ConditionId == 0).Sum(row => (long)row.Value);
            if (recordedCoreLevels < savedCoreLevels)
                user.AddTrigger(Trigger.CharacterCore, (int)(savedCoreLevels - recordedCoreLevels));

            var challenges = data.TriggerTable.Values.Where(mission => mission.HandlerType == HandlerType.Achievement)
                .ToArray();
            var rookie = challenges.Where(mission => mission.Trigger == Trigger.WinArena && mission.ConditionValue == 5)
                .OrderBy(mission => mission.Id).FirstOrDefault();
            if (rookie != null)
                AddDailyCredit(RookieChallengeCredit, 5, rookie.ConditionId);

            var social = challenges.Where(mission => mission.Trigger == Trigger.SendFriendShipPoint &&
                mission.ConditionValue == 50).OrderBy(mission => mission.Id).FirstOrDefault();
            if (social != null)
                AddDailyCredit(SocialChallengeCredit, 30, social.ConditionId);

            foreach (var group in challenges.Where(mission => mission.Trigger is
                Trigger.ChampionArenaGambleWinAll or Trigger.ChampionArenaGambleLoseAll)
                .GroupBy(mission => (mission.Trigger, mission.ConditionId)))
            {
                int target = group.Max(mission => mission.ConditionValue);
                if (target > 0 && !context.Triggers.Any(row => row.UserId == user.ID &&
                    row.Type == group.Key.Trigger && row.ConditionId == group.Key.ConditionId && row.Value >= target))
                    user.AddTrigger(group.Key.Trigger, target, group.Key.ConditionId);
            }

            void AddDailyCredit(Trigger type, int amount, int conditionId)
            {
                long start = TriggerModelNew.GetStoredTimestamp(JsonDb.GetDailyMissionStart(DateTime.UtcNow));
                long credited = context.Triggers.Where(row => row.UserId == user.ID &&
                    row.Type == type && row.ConditionId == conditionId && row.CreatedAt >= start)
                    .Sum(row => (long)row.Value);
                if (credited < amount)
                    user.AddTrigger(type, (int)(amount - credited), conditionId);
            }

            void ReportMaximum(Trigger type, int value)
            {
                if (value > 0 && !context.Triggers.Any(row => row.UserId == user.ID &&
                    row.Type == type && row.ConditionId == 0 && row.Value >= value))
                    user.AddTrigger(type, value);
            }
        }
    }
}
