using Phantom.Server.Data;

namespace Phantom.Server.LobbyServer.Lostsector;

[GameRequest("/lostsector/get")]
public class GetLostSectorData : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqGetLostSectorData req = await ReadData<ReqGetLostSectorData>();
        User user = GetUser();

        ResGetLostSectorData response = new();

        foreach (KeyValuePair<int, LostSectorRecord> item in GameData.Instance.LostSector)
        {
            if (item.Value.OpenConditionType == ContentOpenType.Stage && user.IsStageCompleted(item.Value.OpenConditionValue))
            {
                response.ClearStages.Add(new NetFieldStageData() { StageId = item.Value.OpenConditionValue });
            }

            if (user.LostSectorData.TryGetValue(item.Key, out LostSectorData? progress))
                response.LostSector.Add(CreateSectorState(item.Key, progress));
        }

        await WriteDataAsync(response);
    }

    internal static NetUserLostSectorData CreateSectorState(int sectorId, LostSectorData progress)
    {
        var sector = GameData.Instance.LostSector[sectorId];
        var map = GameData.Instance.MapData[sector.FieldId];
        return new NetUserLostSectorData
        {
            SectorId = sectorId,
            IsOpen = progress.IsOpen,
            IsPlaying = progress.IsPlaying,
            CurrentClearStageCount = progress.ClearedStages.Count,
            MaxClearStageCount = map.StageSpawner.Count,
            RewardCount = progress.ObtainedRewards,
            IsFinalReward = progress.ReceivedFinalReward,
            IsPerfectReward = progress.CompletedPerfectly
        };
    }
}
