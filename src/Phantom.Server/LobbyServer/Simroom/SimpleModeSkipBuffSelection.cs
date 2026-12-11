using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Simroom;

[GameRequest("/simroom/simplemode/skipbuffselection")]
public class SimpleModeSkipBuffSelection : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqSkipSimRoomSimpleModeBuffSelection>();
        User user = GetUser();
        ResSkipSimRoomSimpleModeBuffSelection response = new()
        {
            Result = SimRoomResult.Reset,
        };

        user.ResetableData.SimRoomData.Entered = false;

        JsonDb.Save();

        await WriteDataAsync(response);
    }
}