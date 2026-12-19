using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event.Minigame.IsLandBreaker;

[GameRequest("/event/minigame/islandbreaker/buff/reset")]
public class BuffReset : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqResetMiniGameIslandBreakerBuff>();
        var user = GetUser();
        var response = new ResResetMiniGameIslandBreakerBuff();
        lock (user)
        {
            if (user.IsLandBreakerDatas.TryGetValue(req.IslandBreakerId, out var state) &&
                state.Currencies.TryGetValue(2, out var balance))
            {
                var buffs = GameData.Instance.EventIslandBreakerBuffTable.Values
                    .Where(x => state.Buffs.Contains(x.Id)).ToList();
                int refund = buffs.Where(x => x.BuffLevel > 0).Sum(x => x.BuffCurrencyCount);
                state.Buffs = buffs.Where(x => x.BuffLevel == 0).Select(x => x.Id).ToList();
                balance.CurrentAmount = Math.Min(checked(balance.CurrentAmount + refund), balance.MaxLimit);
                response.NewBuffCurrencyAmount = balance.CurrentAmount;
                JsonDb.Save();
            }
        }
        await WriteDataAsync(response);
    }
}
