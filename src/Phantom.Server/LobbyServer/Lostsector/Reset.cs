using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Lostsector;

[GameRequest("/lostsector/reset")]
public class Reset : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqResetLostSector req = await ReadData<ReqResetLostSector>();
        User user = GetUser();
        if (!user.LostSectorData.TryGetValue(req.SectorId, out LostSectorData? progress) ||
            !progress.IsOpen ||
            !GameData.Instance.LostSector.TryGetValue(req.SectorId, out var sector))
        {
            throw new BadHttpRequestException("Lost Sector is not open", 400);
        }

        var map = GameData.Instance.MapData[sector.FieldId];
        var rewardPositions = map.ItemSpawner.Select(item => item.PositionId).ToHashSet();
        ResResetLostSector response = new();
        lock (progress)
        {
            foreach (var position in progress.Objects.Keys.Where(position => !rewardPositions.Contains(position)).ToArray())
                progress.Objects.Remove(position);

            progress.IsPlaying = false;
            progress.Json = "";
            progress.ClearedStages.Clear();
            progress.TeamPositions.Clear();

            response.Lostsector = GetLostSectorData.CreateSectorState(req.SectorId, progress);
            JsonDb.Save();
        }

        await WriteDataAsync(response);
    }
}
