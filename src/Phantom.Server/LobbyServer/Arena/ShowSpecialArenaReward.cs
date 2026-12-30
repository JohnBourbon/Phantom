using Phantom.Server.Data;

namespace Phantom.Server.LobbyServer.Arena;

[GameRequest("/arena/special/showreward")]
public class ShowSpecialArenaReward : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqShowSpecialArenaReward>();
        var user = GetUser();
        var reward = new NetRewardData
        {
            Currency = { new NetCurrencyData
            {
                Type = (int)CurrencyType.ArenaChip,
                FinalValue = user.GetCurrencyVal(CurrencyType.ArenaChip)
            } },
            Point = { new NetPointData { Tid = (int)PointType.ArenaSpecialPoint } }
        };
        await WriteDataAsync(new ResShowSpecialArenaReward { Reward = reward });
    }
}
