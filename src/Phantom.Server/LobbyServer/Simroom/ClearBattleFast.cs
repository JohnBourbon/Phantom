using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Simroom;

[GameRequest("/simroom/fastclearbattle")]
public class ClearBattleFast : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqFastClearSimRoomBattle>();
        var user = GetUser();
        ResFastClearSimRoomBattle response;
        lock (user)
            response = Complete(user, request);
        await WriteDataAsync(response);
    }

    private static ResFastClearSimRoomBattle Complete(User user, ReqFastClearSimRoomBattle request)
    {
        user.ResetDataIfNeeded();
        var response = new ResFastClearSimRoomBattle { Result = SimRoomResult.Reset };
        if (SimRoomRun.FindEvent(user, request.Location, request.Event) is not { } roomEvent ||
            !GameData.Instance.SimulationRoomBattleEventTable.TryGetValue(roomEvent.Battle.Id, out var config))
            return response;

        var battle = roomEvent.Battle;
        if (battle.Progress == (int)SimRoomBattleEventProgress.NotCleared)
        {
            if (!SimRoomRun.CanStart(user, roomEvent) || !config.IsUseQuickBattle ||
                battle.PendingRoster.Length > 0 || SimRoomRun.GetRoster(user, request.TeamNumber) is not { } roster)
                return response;

            var hps = user.ResetableData.SimRoomData.RemainingHps.ToDictionary(hp => hp.Csn, hp => hp.Hp);
            long combat = roster.Where(csn => hps.GetValueOrDefault(csn, SimRoomRun.FullHp) > 0)
                .Sum(csn => (long)FormulaUtils.CalculateCP(user, csn));
            if (combat <= 0 || combat < config.StandardBattlePower)
                return response;

            SimRoomRun.Select(user, roomEvent);
            battle.PendingTeam = request.TeamNumber;
            SimRoomHelper.UpdateUserRemainingHps(user, teamNumber: request.TeamNumber);
            battle.RemainingTargetHealth = 0;
            battle.Progress = (int)SimRoomBattleEventProgress.RewardWaiting;
            SimRoomHelper.GetBuffOptions(user, request.Location);
            JsonDb.Save();
        }

        if (battle.Progress == (int)SimRoomBattleEventProgress.RewardWaiting &&
            battle.PendingTeam == request.TeamNumber)
        {
            response.Result = SimRoomResult.Success;
            response.BuffOptions.AddRange(battle.BuffOptions);
            SimRoomRun.AddTeam(user, request.TeamNumber, response.Teams);
        }
        return response;
    }
}
