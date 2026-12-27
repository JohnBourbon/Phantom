using System.Text.RegularExpressions;
using Phantom.Server.Data;

namespace Phantom.Server.LobbyServer.TriggerController;

internal static class CampaignStoryProgress
{
    // Older chapters use d_main_04af_01, while newer ones can use d_main_39_af_01.
    private static readonly Regex PostChapterEpisode = new(@"^d_main_[0-9]+_?af_[0-9]+(?:_|$)");

    internal static bool HasPendingPostChapterDialogue(MainQuestRecord quest, ICollection<string> watchedEpisodes) =>
        quest.EpisodeId is { } episodeId && PostChapterEpisode.IsMatch(episodeId) &&
        !watchedEpisodes.Contains(episodeId);

    // The client finishes CampaignView quests as soon as the campaign opens, without reporting their dialogue first.
    // Requiring the dialogue would reject the quest and lock the player out of the campaign.
    internal static bool IsWaitingForDialogue(User user, MainQuestRecord quest, ICollection<string> watchedEpisodes) =>
        HasPendingPostChapterDialogue(quest, watchedEpisodes) &&
        !(quest.Category == Category.CampaignView && user.MainQuestData.ContainsKey(quest.Id));

    internal static MainQuestRecord? FindFinishableQuest(User user, int questId)
    {
        var chain = GetVerifiedQuestChain(user).ToList();
        if (chain.Find(quest => quest.Id == questId) is { } verified)
            return verified;

        int nextId = chain.Count > 0 ? chain[^1].NextMainQuestId : 1;
        return questId == nextId && GameData.Instance.QuestDataRecords.TryGetValue(questId, out var next) &&
            next.Category == Category.CampaignView ? next : null;
    }

    internal static IEnumerable<KeyValuePair<int, bool>> GetVisibleMainQuests(User user)
    {
        var visibleIds = GetVerifiedQuestChain(user).Select(quest => quest.Id).ToHashSet();
        return user.MainQuestData.Where(entry => visibleIds.Contains(entry.Key));
    }

    internal static IEnumerable<MainQuestRecord> GetVerifiedQuestChain(User user, bool requireWatchedDialogue = true)
    {
        var data = GameData.Instance;
        var watchedEpisodes = user.CompletedScenarios.ToHashSet(StringComparer.Ordinal);
        var clearedStages = user.FieldInfoNew.Values.SelectMany(field => field.CompletedStages).ToHashSet();
        var visited = new HashSet<int>();
        int questId = 1;

        while (questId is not (0 or 9999) && visited.Add(questId) &&
               data.QuestDataRecords.TryGetValue(questId, out var quest))
        {
            if ((quest.Category == Category.CampaignClear && !HasClearedQuestStage(quest, clearedStages)) ||
                (requireWatchedDialogue && IsWaitingForDialogue(user, quest, watchedEpisodes)))
                yield break;

            yield return quest;
            questId = quest.NextMainQuestId;
        }
    }

    internal static bool HasClearedQuestStage(MainQuestRecord quest, HashSet<int> clearedStages) =>
        quest.ConditionId?.Any(condition => condition.ConditionId > 0 &&
            clearedStages.Contains(condition.ConditionId)) == true;

    internal static bool MeetsStageEntryCondition(User user, CampaignStageRecord stage)
    {
        if (stage.EnterCondition <= 0)
            return true;

        return GetVerifiedQuestChain(user).Any(quest => quest.Id == stage.EnterCondition &&
            (quest.Category == Category.CampaignClear || user.MainQuestData.ContainsKey(quest.Id)));
    }
}
