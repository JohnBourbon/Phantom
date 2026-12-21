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

    internal static IEnumerable<KeyValuePair<int, bool>> GetVisibleMainQuests(User user)
    {
        var quests = GameData.Instance.QuestDataRecords;
        var watchedEpisodes = user.CompletedScenarios.ToHashSet(StringComparer.Ordinal);
        var earlierQuests = new HashSet<int>();
        int questId = 1;

        while (questId is not (0 or 9999) && quests.TryGetValue(questId, out var quest))
        {
            // Later completions can move the client's active quest past an unwatched episode.
            // Keep the stored reward flags and expose that progress again after the episode plays.
            if (HasPendingPostChapterDialogue(quest, watchedEpisodes))
                return user.MainQuestData.Where(entry => earlierQuests.Contains(entry.Key));

            if (!earlierQuests.Add(questId))
                break;

            questId = quest.NextMainQuestId;
        }

        return user.MainQuestData;
    }
}
