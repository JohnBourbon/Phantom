using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Lostsector;

[GameRequest("/lostsector/perfectreward")]
public class GetPerfectReward : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqLostSectorPerfectReward req = await ReadData<ReqLostSectorPerfectReward>();
        User user = GetUser();

        ResLostSectorPerfectReward response = new()
        {
            Reward = new NetRewardData { IsEmptyReward = true }
        };

        if (user.LostSectorData.TryGetValue(req.SectorId, out LostSectorData? progress) &&
            GameData.Instance.LostSector.TryGetValue(req.SectorId, out var sector) &&
            sector.FieldId is { } fieldId && GameData.Instance.MapData.TryGetValue(fieldId, out var map))
        {
            lock (progress)
            {
                if (progress.IsOpen && !progress.CompletedPerfectly && progress.ReceivedFinalReward &&
                    map.StageSpawner.All(stage => progress.ClearedStages.ContainsKey(stage.PositionId)) &&
                    map.ItemSpawner.All(item => progress.Objects.ContainsKey(item.PositionId)))
                {
                    response.Reward = RewardUtils.RegisterRewardsForUser(user, sector.ExplorationReward);
                    progress.CompletedPerfectly = true;
                    JsonDb.Save();
                }
            }
        }

        await WriteDataAsync(response);
    }
}

