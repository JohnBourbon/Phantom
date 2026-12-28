using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event.Mission;

internal static class AliceDiaryProgress
{
    internal const int EventId = 20002;
    // Keep temporary diary progress separate from recorded Arena matches.
    internal const Trigger RookieArenaDiaryCredit = (Trigger)(-EventId);
    internal static readonly bool AutoCompleteRookieArenaMissions = true;

    private const int AliceNameCode = 5004;
    private const int AcademyLesson94 = 9004;
    private const int FirstAliceEpisodeCondition = 61;

    internal static void Sync(User user, GameContext context)
    {
        lock (user)
        {
            SyncRookieArenaMissions(user, context);

            ReportRecruitmentHistory(user, context);

            if (user.CompletedTacticAcademyLessons.Contains(AcademyLesson94))
                Report(user, context, Trigger.TacticAcademyFinish94, 1);

            int bondLevel = user.BondInfo.Where(bond => bond.NameCode == AliceNameCode)
                .Select(bond => bond.Lv).DefaultIfEmpty().Max();
            ReportMaximum(user, context, Trigger.CharacterAttractiveLevelMax, bondLevel, AliceNameCode);

            for (int episode = 1; episode <= 5; episode++)
            {
                if (user.CompletedScenarios.Contains($"d_nikke_alice_{episode:00}"))
                    Report(user, context, Trigger.AliceAccessAttractiveScenario, 1,
                        FirstAliceEpisodeCondition + episode - 1);
            }

            var alice = user.Characters.Where(character =>
                GameData.Instance.CharacterTable.TryGetValue(character.Tid, out var record) &&
                record.NameCode == AliceNameCode).ToArray();
            if (alice.Length != 0)
            {
                ReportMaximum(user, context, Trigger.AliceSkill1Level, alice.Max(character => character.Skill1Lvl));
                ReportMaximum(user, context, Trigger.AliceSkillBurstLevel, alice.Max(character => character.UltimateLevel));
                var serials = alice.Select(character => (long)character.Csn).ToHashSet();
                foreach (var collection in user.FavoriteItems.Where(item => serials.Contains(item.Csn)))
                    RecordCollection(user, context, collection);

                var awakened = user.EquipmentAwakenings.Select(equipment => equipment.Isn).ToHashSet();
                if (user.Items.Any(item => serials.Contains(item.Csn) && awakened.Contains(item.Isn)))
                    Report(user, context, Trigger.AliceEquipItemOverload, 1);
            }

            foreach (var (sector, progress) in user.LostSectorData)
            {
                if (progress.ReceivedFinalReward)
                    Report(user, context, Trigger.LostSectorClear, 1, sector);
            }

            var clears = user.InterceptionHistory;
            ReportMaximum(user, context, Trigger.InterceptNormalClearWithCondition,
                clears.Where(clear => clear.Type >= (int)InterceptType.InterceptNormalLevel2)
                    .Select(clear => clear.Step).DefaultIfEmpty().Max());
            ReportMaximum(user, context, Trigger.InterceptSpecialClearWithCondition,
                clears.Where(clear => clear.Type >= (int)InterceptType.InterceptSpecial)
                    .Select(clear => clear.Step).DefaultIfEmpty().Max());

            var chapters = GameData.Instance.SimulationRoomChapterTable;
            var completedChapterIds = context.Triggers.Where(trigger => trigger.UserId == user.ID &&
                trigger.Type == Trigger.SimulationRoomClearCount1Only && trigger.Value > 0)
                .Select(trigger => trigger.ConditionId).Distinct().ToArray();
            var highestChapter = completedChapterIds.Select(id => chapters.GetValueOrDefault(id))
                .OfType<SimulationRoomChapterRecord>()
                .OrderByDescending(chapter => chapter.DifficultyId).ThenByDescending(chapter => chapter.Chapter)
                .FirstOrDefault();
            if (highestChapter != null)
            {
                foreach (var mission in GameData.Instance.DailyEventTable.Values.Where(mission =>
                             mission.EventId == EventId && mission.Trigger == Trigger.SimulationRoomClearCount1Only))
                {
                    if (chapters.TryGetValue(mission.ConditionId, out var required) &&
                        (highestChapter.DifficultyId > required.DifficultyId ||
                         (highestChapter.DifficultyId == required.DifficultyId && highestChapter.Chapter >= required.Chapter)))
                        Report(user, context, mission.Trigger, 1, mission.ConditionId);
                }
            }
        }
    }

    private static void ReportRecruitmentHistory(User user, GameContext context)
    {
        long recorded = context.Triggers.Where(trigger => trigger.UserId == user.ID &&
            (trigger.Type == Trigger.GachaCharacter || trigger.Type == TriggerModelNew.RecordedRecruitment))
            .Sum(trigger => (long)trigger.Value);
        int total = user.GetGachaTotalCount();
        if (recorded < total)
            user.AddTrigger(Trigger.GachaCharacter, (int)(total - recorded));
    }

    internal static bool IsRookieArenaMission(DailyEventRecord mission) =>
        mission.EventId == EventId && mission.Trigger == Trigger.RookieArenaPlayCount;

    private static void SyncRookieArenaMissions(User user, GameContext context)
    {
        var data = GameData.Instance;
        if (!AutoCompleteRookieArenaMissions || !data.eventManagers.ContainsKey(EventId))
            return;

        var setting = data.DailyMissionEventSettingTable.Values.FirstOrDefault(entry => entry.EventId == EventId);
        if (setting is null || !ObtainDailyMissionReward.HasUnlockedEvent(user, setting))
            return;

        EventHelper.GetDailyMissionEventStart(user, EventId);
        var state = user.EventMissionInfo[EventId];
        int target = data.DailyEventTable.Values
            .Where(mission => IsRookieArenaMission(mission) && ObtainDailyMissionReward.IsDayUnlocked(state, mission))
            .Select(mission => mission.ConditionValue)
            .DefaultIfEmpty()
            .Max();

        Report(user, context, RookieArenaDiaryCredit, target);
    }

    internal static void RecordCollection(User user, GameContext context, NetUserFavoriteItemData item)
    {
        lock (user)
        {
            var data = GameData.Instance;
            if (item.Csn == 0 ||
                !data.FavoriteItemTable.TryGetValue(item.Tid, out var collection) ||
                collection.FavoriteType != FavoriteItemType.Collection ||
                collection.FavoriteRare != FavoriteItemRare.SR)
                return;

            var owner = user.Characters.FirstOrDefault(character => character.Csn == item.Csn);
            if (owner is null ||
                !data.CharacterTable.TryGetValue(owner.Tid, out var characterData) ||
                characterData.NameCode != AliceNameCode ||
                !data.CharacterShotTable.TryGetValue(characterData.ShotId, out var shot) ||
                shot.WeaponType != collection.WeaponType)
                return;

            Report(user, context, Trigger.AliceEquipCollectionItemSR, 1);
            ReportMaximum(user, context, Trigger.AliceEquipCollectionItemLevel, item.Lv);
        }
    }

    private static void Report(User user, GameContext context, Trigger type, int total, int conditionId = 0)
    {
        if (total <= 0)
            return;

        long reported = context.Triggers
            .Where(trigger => trigger.UserId == user.ID && trigger.Type == type &&
                trigger.ConditionId == conditionId)
            .Sum(trigger => (long)trigger.Value);
        if (reported < total)
            user.AddTrigger(type, (int)(total - reported), conditionId);
    }

    internal static bool UsesHighestValue(DailyEventRecord mission) =>
        mission.EventId == EventId && mission.Trigger is
            Trigger.AliceSkill1Level or Trigger.AliceSkillBurstLevel or Trigger.AliceEquipCollectionItemLevel or
            Trigger.CharacterAttractiveLevelMax or Trigger.InterceptNormalClearWithCondition or
            Trigger.InterceptSpecialClearWithCondition;

    private static void ReportMaximum(User user, GameContext context, Trigger type, int value, int conditionId = 0)
    {
        if (value > 0 && !context.Triggers.Any(trigger => trigger.UserId == user.ID &&
                trigger.Type == type && trigger.ConditionId == conditionId && trigger.Value >= value))
            user.AddTrigger(type, value, conditionId);
    }
}
