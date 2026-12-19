using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.LobbyServer.Event.StoryEvent;

namespace Phantom.Server.LobbyServer.Event.StoryEvent;

[GameRequest("/event/storydungeon/get")]
public class GetStoryDungeon : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqStoryDungeonEventData>();
        var user = GetUser();
        if (!GameData.Instance.EventStoryTable.Values.Any(x => x.EventId == req.EventId))
        {
            ctx!.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }
        var response = new ResStoryDungeonEventData();
        lock (user)
        {
            response.RemainTicket = EventStoryHelper.GetTicket(user, req.EventId);
            response.TeamData = user.UserTeams.TryGetValue((int)TeamType.StoryEvent, out var team)
                ? team : new NetUserTeamData { Type = (int)TeamType.StoryEvent };
            var state = user.EventInfo[req.EventId];
            if (state.LastStage > 0 && !state.ClearedStages.Contains(state.LastStage) &&
                EventBattle.Resolve(req.EventId, state.LastStage, out _, out _, out _))
                state.ClearedStages.Add(state.LastStage);
            foreach (var group in state.ClearedStages
                .Where(id => EventBattle.Resolve(req.EventId, id, out _, out _, out _))
                .GroupBy(id =>
                {
                    EventBattle.Resolve(req.EventId, id, out _, out var difficulty, out _);
                    return difficulty.Id;
                }))
                response.LastClearedEventStageList.Add(new NetLastClearedEventStageData
                {
                    DifficultyId = group.Key,
                    StageId = group.Max()
                });
            // A fresh query opens a new quick battle operation.
            state.CompletedBattleResponses.Clear();
            JsonDb.Save();
        }
        await WriteDataAsync(response);
    }
}
