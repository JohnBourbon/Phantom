using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Archive;

[GameRequest("/archive/storydungeon/get")]
public class GetArchiveStoryDungeon : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqGetArchiveStoryDungeon>();
        var user = GetUser();
        var response = new ResGetArchiveStoryDungeon
        {
            TeamData = new NetUserTeamData { LastContentsTeamNumber = 1, Type = 1 }
        };

        lock (user)
        {
            if (!user.EventInfo.TryGetValue(request.EventId, out var state))
            {
                state = new EventData();
                user.EventInfo[request.EventId] = state;
                JsonDb.Save();
            }

            var stages = GameData.Instance.archiveEventDungeonStageRecords;
            var clearedByGroup = state.ClearedStages.Append(state.LastStage)
                .Select(id => stages.GetValueOrDefault(id))
                .OfType<ArchiveEventDungeonStageRecord>()
                .GroupBy(stage => stage.Group)
                .ToDictionary(group => group.Key, group => group.MaxBy(stage => stage.Step)!.Id);
            foreach (var difficulty in ArchiveDungeonProgress.GetDifficulties(request.EventId))
            {
                if (clearedByGroup.TryGetValue(difficulty.StageGroup, out int lastStage))
                    response.LastClearedArchiveStageList.Add(new NetLastClearedArchiveStage
                    {
                        DifficultyId = difficulty.Id,
                        StageId = lastStage
                    });
            }

            if (response.LastClearedArchiveStageList.Count == 0)
                response.LastClearedArchiveStageList.Add(new NetLastClearedArchiveStage
                {
                    DifficultyId = state.Diff,
                    StageId = state.LastStage
                });
        }

        await WriteDataAsync(response);
    }
}
