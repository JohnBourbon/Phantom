using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Outpost;

[GameRequest("/outpost/showoutpostbattlereward")]
public class ShowBattleReward : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqShowOutpostBattleReward req = await ReadData<ReqShowOutpostBattleReward>();
        User user = GetUser();
        user.ResetDataIfNeeded();

        var battleTime = NetUtils.GetOutpostBattleTime(DateTime.UtcNow - user.BattleTime);

        ResShowOutpostBattleReward response = new()
        {
            OutpostBattleLevel = user.OutpostBattleLevel,
            OutpostBattleTime = battleTime,

            BattleTime = battleTime.BattleTime,
            FastBattleCount = user.ResetableData.WipeoutCount,
            MaxBattleTime = battleTime.MaxBattleTime,

            Reward = NetUtils.GetAccumulatedOutpostReward(user, battleTime)
        };
        response.TimeRewardBuffs.AddRange(NetUtils.GetOutpostTimeReward(user));


        await WriteDataAsync(response);
    }
}
