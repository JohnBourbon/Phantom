using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Mission;

internal static class ChallengeProgress
{
    internal const int DailyPackageListId = 300109;
    internal const int NewCommanderBannerId = 4;
    internal const Trigger RookieChallengeCredit = (Trigger)(-1_000_000_039);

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

            // Credit the initial Rookie Arena challenge, matching the Arena mission workaround.
            var rookie = GameData.Instance.TriggerTable.Values
                .Where(mission => mission.HandlerType == HandlerType.Achievement &&
                    mission.Trigger == Trigger.WinArena && mission.ConditionValue == 5)
                .OrderBy(mission => mission.Id).FirstOrDefault();
            if (rookie != null)
            {
                long progress = context.Triggers.Where(row => row.UserId == user.ID &&
                    (row.Type == Trigger.WinArena || row.Type == RookieChallengeCredit) &&
                    row.ConditionId == rookie.ConditionId).Sum(row => (long)row.Value);
                if (progress < rookie.ConditionValue)
                    user.AddTrigger(RookieChallengeCredit, (int)(rookie.ConditionValue - progress), rookie.ConditionId);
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
