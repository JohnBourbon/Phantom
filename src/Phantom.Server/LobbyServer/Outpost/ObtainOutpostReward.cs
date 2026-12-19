using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Outpost;

[GameRequest("/outpost/obtainoutpostbattlereward")]
public class ObtainOutpostReward : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqObtainOutpostBattleReward req = await ReadData<ReqObtainOutpostBattleReward>();
        User user = GetUser();

        ResObtainOutpostBattleReward response = new();
        lock (user)
        {
            var now = DateTime.UtcNow;
            var accumulated = NetUtils.GetOutpostBattleTime(now - user.BattleTime);
            response.OutpostBattleTime = NetUtils.GetOutpostBattleTime(TimeSpan.Zero);
            response.MaxBattleTime = response.OutpostBattleTime.MaxBattleTime;
            response.Reward = NetUtils.GetAccumulatedOutpostReward(user, accumulated, addToUser: true);

            user.BattleTime = now;
            if (response.Reward.Currency.Any(currency => currency.Value > 0))
                user.AddTrigger(Trigger.OutpostBattleReward, 1);

            JsonDb.Save();
        }

        await WriteDataAsync(response);
    }
}
