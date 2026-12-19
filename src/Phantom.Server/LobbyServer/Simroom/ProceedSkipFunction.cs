using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Simroom;

[GameRequest("/simroom/proceedskipfunction")]
public class ProceedSkipFunction : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqProceedSimRoomSkipFunction>();
        var user = GetUser();
        var response = new ResProceedSimRoomSkipFunction { Result = SimRoomResult.Reset };
        lock (user)
        {
            user.ResetDataIfNeeded();
            var choice = SimRoomRun.FindChoice(user, request.Location, request.Event, request.SelectionNumber,
                request.SelectionGroupElementId, out var roomEvent);
            if (choice is not null && roomEvent is not null &&
                GameData.Instance.SimulationRoomSelectionGroupTable.TryGetValue(choice.Id, out var config) &&
                config.EventFunctionType == SimulationRoomEventFunctionType.None)
            {
                if (!choice.IsDone)
                {
                    SimRoomRun.CompleteChoice(user, roomEvent, choice);
                    JsonDb.Save();
                }
                response.Result = SimRoomResult.Success;
            }
        }
        await WriteDataAsync(response);
    }
}
