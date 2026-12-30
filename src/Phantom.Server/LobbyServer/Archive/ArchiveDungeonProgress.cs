using Phantom.Server.Data;

namespace Phantom.Server.LobbyServer.Archive;

internal static class ArchiveDungeonProgress
{
    internal static IEnumerable<ArchiveEventDungeonDifficultRecord> GetDifficulties(int eventId)
    {
        var data = GameData.Instance;
        var groups = data.archiveEventStoryRecords.Values
            .Where(story => story.EventId == eventId)
            .SelectMany(story => new[] { story.DungeonId1, story.DungeonId2 })
            .Where(id => id > 0)
            .Select(id => data.ArchiveEventDungeonreRecordRaws.GetValueOrDefault(id)?.DifficultGroup ?? 0)
            .Where(group => group > 0)
            .ToHashSet();
        return data.ArchiveEventDungeonDifficultRecords.Values.Where(difficulty => groups.Contains(difficulty.Group));
    }

    internal static bool HasCleared(EventData state, ArchiveEventDungeonStageRecord stage)
    {
        var stages = GameData.Instance.archiveEventDungeonStageRecords;
        return state.ClearedStages.Append(state.LastStage).Any(id =>
            id == stage.Id || (stages.TryGetValue(id, out var cleared) &&
                cleared.Group == stage.Group && cleared.Step > stage.Step));
    }
}
