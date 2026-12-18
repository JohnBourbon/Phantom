using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Simroom;

[GameRequest("/simroom/clearbattle")]
public class ClearBattle : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqClearSimRoomBattle>();
        var user = GetUser();
        ResClearSimRoomBattle response;
        lock (user)
            response = Complete(user, request);
        await WriteDataAsync(response);
    }

    private static ResClearSimRoomBattle Complete(User user, ReqClearSimRoomBattle request)
    {
        user.ResetDataIfNeeded();
        var response = new ResClearSimRoomBattle { Result = SimRoomResult.Reset };
        if (SimRoomRun.FindEvent(user, request.Location, request.Event) is not { } roomEvent ||
            roomEvent.Battle.Id <= 0 || request.TeamNumber <= 0)
            return response;

        var battle = roomEvent.Battle;
        if (battle.Progress != (int)SimRoomBattleEventProgress.NotCleared)
        {
            if (battle.PendingTeam == request.TeamNumber && battle.Progress == (int)SimRoomBattleEventProgress.RewardWaiting)
            {
                response.Result = SimRoomResult.Success;
                response.BuffOptions.AddRange(battle.BuffOptions);
                SimRoomRun.AddTeam(user, request.TeamNumber, response.Teams);
            }
            return response;
        }

        long finishedAt = request.AntiCheatAdditionalInfo?.ClientLocalTime ?? 0;
        if (!roomEvent.Selected || !SimRoomRun.CanStart(user, roomEvent) ||
            battle.PendingTeam != request.TeamNumber || battle.PendingRoster.Length == 0 ||
            SimRoomRun.GetRoster(user, request.TeamNumber) is not { } roster ||
            !roster.SequenceEqual(battle.PendingRoster) ||
            (finishedAt > 0 && battle.EnteredAt > finishedAt) ||
            request.RemainingTargetHp is < 0 or > SimRoomRun.FullHp ||
            request.BattleResult is < 0 or > 2 ||
            request.RemainingHps.Any(hp => !roster.Contains(hp.Csn) || hp.Hp is < -1 or > SimRoomRun.FullHp) ||
            request.RemainingHps.Select(hp => hp.Csn).Distinct().Count() != request.RemainingHps.Count)
            return response;

        bool won = request.BattleResult == 1;
        if (won && (request.RemainingTargetHp != 0 || request.RemainingHps.Count == 0 ||
            !request.RemainingHps.Any(hp => hp.Hp > 0)))
            return response;

        var currentHp = user.ResetableData.SimRoomData.RemainingHps.ToDictionary(hp => hp.Csn, hp => hp.Hp);
        if (request.AntiCheatBattleData is { } report &&
            report.Characters.Any(character => character.Csn > 0 && !roster.Contains(character.Csn)))
            return response;
        if (request.RemainingHps.Any(hp => hp.Hp > 0 && currentHp.GetValueOrDefault(hp.Csn, SimRoomRun.FullHp) <= 0))
            return response;

        SimRoomHelper.UpdateUserRemainingHps(user, [.. request.RemainingHps], request.TeamNumber);
        battle.PendingRoster = [];
        if (won)
        {
            battle.RemainingTargetHealth = 0;
            battle.Progress = (int)SimRoomBattleEventProgress.RewardWaiting;
            response.BuffOptions.AddRange(SimRoomHelper.GetBuffOptions(user, request.Location));
        }
        else
        {
            battle.PendingTeam = 0;
            battle.RemainingTargetHealth = request.RemainingTargetHp;
        }
        SimRoomRun.AddTeam(user, request.TeamNumber, response.Teams);
        response.Result = SimRoomResult.Success;
        JsonDb.Save();
        return response;
    }
}
