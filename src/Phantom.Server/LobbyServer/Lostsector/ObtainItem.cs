using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Lostsector;

[GameRequest("/lostsector/obtainitem")]
public class ObtainItem : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqObtainLostSectorItem req = await ReadData<ReqObtainLostSectorItem>();
        User user = GetUser();

        LostSectorData progress = user.LostSectorData[req.SectorId];
        var map = GameData.Instance.MapData[GameData.Instance.LostSector[req.SectorId].FieldId];
        var rewardEntry = map.ItemSpawner.FirstOrDefault(x => x.PositionId == req.Object.PositionId)
            ?? throw new BadHttpRequestException("Lost Sector reward not found", 400);
        FieldItemRecord positionReward = GameData.Instance.FieldItems[rewardEntry.ItemId];

        ResObtainLostSectorItem response = new();
        lock (progress)
        {
            if (!progress.Objects.ContainsKey(req.Object.PositionId))
            {
                response.Reward = RewardUtils.RegisterRewardsForUser(user, positionReward.TypeValue);
                progress.Objects.Add(req.Object.PositionId, req.Object);
                progress.ObtainedRewards++;
                if (positionReward.IsFinalReward)
                    progress.ReceivedFinalReward = true;

                JsonDb.Save();
            }
            else
            {
                response.Reward = new NetRewardData { IsEmptyReward = true };
            }

            response.BoxCount = progress.ObtainedRewards;
        }

        await WriteDataAsync(response);
    }
}

