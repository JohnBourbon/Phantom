using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Simroom;

[GameRequest("/simroom/selectselectionevent")]
public class SelectSelectionEvent : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqSelectSimRoomSelectionEvent>();
        var user = GetUser();
        var response = new ResSelectSimRoomSelectionEvent { Result = SimRoomResult.Reset };
        lock (user)
        {
            user.ResetDataIfNeeded();
            if (SimRoomRun.FindEvent(user, request.Location, request.Event) is { } roomEvent &&
                roomEvent.Selection.Id == request.Event && SimRoomRun.CanStart(user, roomEvent) &&
                roomEvent.Selection.Group.Any(choice => choice.SelectionNumber == request.SelectionNumber) &&
                !SimRoomRun.IsComplete(roomEvent))
            {
                SimRoomRun.Select(user, roomEvent);
                roomEvent.Selection.SelectedNumber = request.SelectionNumber;
                JsonDb.Save();
                response.Result = SimRoomResult.Success;
            }
        }
        await WriteDataAsync(response);
    }
}
