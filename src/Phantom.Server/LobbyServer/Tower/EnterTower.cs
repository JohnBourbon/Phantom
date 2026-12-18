namespace Phantom.Server.LobbyServer.Tower;

[GameRequest("/tower/entertower")]
public class EnterTower : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqEnterTower req = await ReadData<ReqEnterTower>();
        User user = GetUser();

        if (!TowerHelper.TryEnter(user, req.TowerId, req.TeamNumber, req.AntiCheatAdditionalInfo?.ClientLocalTime ?? 0))
        {
            ctx!.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        await WriteDataAsync(new ResEnterTower());
    }
}
