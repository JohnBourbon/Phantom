using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Simroom;

[GameRequest("/simroom/selectevent")]
public class SelectEvent : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqSelectSimRoomEvent>();
        var user = GetUser();
        var result = SimRoomResult.Reset;
        lock (user)
        {
            user.ResetDataIfNeeded();
            if (SimRoomRun.FindEvent(user, request.Location, request.Event) is { } roomEvent &&
                (roomEvent.Selected || SimRoomRun.CanStart(user, roomEvent)))
            {
                SimRoomRun.Select(user, roomEvent);
                JsonDb.Save();
                result = SimRoomResult.Success;
            }
        }
        await WriteDataAsync(new ResSelectSimRoomEvent { Result = result });
    }
}
