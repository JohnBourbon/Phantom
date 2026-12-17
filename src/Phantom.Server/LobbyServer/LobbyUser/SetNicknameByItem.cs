using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.LobbyUser;

[GameRequest("/user/setnicknamebyitem")]
public class SetNicknameByItem : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqSetNicknameByItem>();
        await WriteDataAsync(JsonDb.RenameWithItem(GameContext, GetUser(), request.Nickname));
    }
}
