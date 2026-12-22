using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event.Minigame.IsLandBreaker;

[GameRequest("/event/minigame/islandbreaker/buff/upgrade")]
public class BuffUpgrade : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqUpgradeMiniGameIslandBreakerBuff>();
        var user = GetUser();
        var response = new ResUpgradeMiniGameIslandBreakerBuff();
        lock (user)
        {
            var buff = GameData.Instance.EventIslandBreakerBuffTable.GetValueOrDefault(req.UpgradeBuffId);
            if (buff != null && user.IsLandBreakerDatas.TryGetValue(req.IslandBreakerId, out var state) &&
                state.Currencies.TryGetValue(2, out var balance))
            {
                var current = GameData.Instance.EventIslandBreakerBuffTable.Values
                    .Where(x => state.Buffs.Contains(x.Id) && x.BuffGroup == buff.BuffGroup)
                    .OrderByDescending(x => x.BuffLevel).FirstOrDefault();
                if (!state.Buffs.Contains(buff.Id) && buff.BuffLevel == (current?.BuffLevel ?? -1) + 1 &&
                    buff.BuffCurrencyCount >= 0 && balance.CurrentAmount >= buff.BuffCurrencyCount)
                {
                    state.Buffs.Add(buff.Id);
                    balance.CurrentAmount -= buff.BuffCurrencyCount;
                }
                response.NewBuffId = state.Buffs.Contains(buff.Id) ? buff.Id : current?.Id ?? 0;
                response.NewBuffCurrencyAmount = balance.CurrentAmount;
                JsonDb.Save();
            }
        }
        await WriteDataAsync(response);
    }
}
