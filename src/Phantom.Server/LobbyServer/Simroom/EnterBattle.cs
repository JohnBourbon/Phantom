using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Simroom;

[GameRequest("/simroom/enterbattle")]
public class EnterBattle : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqEnterSimRoomBattle>();
        var user = GetUser();
        var result = SimRoomResult.Reset;
        lock (user)
        {
            user.ResetDataIfNeeded();
            var room = user.ResetableData.SimRoomData;
            long enteredAt = request.AntiCheatAdditionalInfo?.ClientLocalTime ?? 0;
            if (SimRoomRun.FindEvent(user, request.Location, request.Event) is { } roomEvent &&
                roomEvent.Battle.Id > 0 && SimRoomRun.CanStart(user, roomEvent) &&
                roomEvent.Battle.Progress == (int)SimRoomBattleEventProgress.NotCleared &&
                (enteredAt == 0 || enteredAt >= roomEvent.Battle.EnteredAt) &&
                SimRoomRun.GetRoster(user, request.TeamNumber) is { } roster &&
                roster.Any(csn => room.RemainingHps.FirstOrDefault(hp => hp.Csn == csn)?.Hp is null or > 0))
            {
                SimRoomRun.Select(user, roomEvent);
                roomEvent.Battle.PendingTeam = request.TeamNumber;
                roomEvent.Battle.PendingRoster = roster;
                roomEvent.Battle.EnteredAt = enteredAt;
                SimRoomHelper.UpdateUserRemainingHps(user, teamNumber: request.TeamNumber);
                JsonDb.Save();
                result = SimRoomResult.Success;
            }
        }
        await WriteDataAsync(new ResEnterSimRoomBattle { Result = result });
    }
}
