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

        ResLostSectorPerfectReward response = new();

        if (user.LostSectorData.TryGetValue(req.SectorId, out LostSectorData? lostSectorData))
        {
            lostSectorData.CompletedPerfectly = true;

            LostSectorRecord sectorInfo = GameData.Instance.LostSector[req.SectorId];

            response.Reward = RewardUtils.RegisterRewardsForUser(user, sectorInfo.ExplorationReward);
        }

        JsonDb.Save();
        await WriteDataAsync(response);
    }
}

