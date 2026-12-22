using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.LobbyServer.Event.StoryEvent;

namespace Phantom.Server.LobbyServer.Event;

[GameRequest("/event/challengestage/get")]
public class GetChallengeStage : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqChallengeEventStageData>();
        var user = GetUser();
        if (!GameData.Instance.EventStoryTable.Values.Any(x => x.EventId == req.EventId))
        {
            ctx!.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }
        var response = new ResChallengeEventStageData();
        lock (user)
        {
            response.RemainTicket = EventStoryHelper.GetTicket(user, req.EventId);
            response.TeamData = user.UserTeams.TryGetValue((int)TeamType.ChallengeModeEvent, out var team)
                ? team : new NetUserTeamData { Type = (int)TeamType.ChallengeModeEvent };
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
