using Phantom.Server.Services;

namespace Phantom.Server.LobbyServer.Guild;

[GameRequest("/guild/unionraid/get")]
public class GetUnionRaidStatus : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetUnionRaidData>();
        var user = GetUser();
        await WriteDataAsync(new ResGetUnionRaidData { Data = UnionRaidService.RaidData(user), BanPeriod = new() });
    }
}
