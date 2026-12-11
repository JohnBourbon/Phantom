using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Minigame.BubbleMarch;

[GameRequest("/arcade/bubblemarch/setoption")]
public class SetOption : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqSetArcadeBubbleMarchOption req = await ReadData<ReqSetArcadeBubbleMarchOption>();
        User user = GetUser();
        ResSetArcadeBubbleMarchOption response = new();

        ArcadeManagerRecord_Raw? arcade = GameData.Instance.ArcadeManagerTable.Values
             .Where(x => x.GameType == ArcadeGameType.BubbleMarch).FirstOrDefault();

        if (user.BubbleMarchDatas.TryGetValue(arcade.GameManagerId, out var marchData))
        {
            marchData.LevelHideOptionActive = req.LevelHideOptionIsActive;
        }
        // TODO
        JsonDb.Save();
        await WriteDataAsync(response);
    }
}