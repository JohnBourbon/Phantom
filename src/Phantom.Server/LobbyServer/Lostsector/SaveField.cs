using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Lostsector;

[GameRequest("/lostsector/savefield")]
public class SaveField : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqSaveLostSectorField req = await ReadData<ReqSaveLostSectorField>();
        User user = GetUser();

        ResSaveLostSectorField response = new();

        if (!user.LostSectorData.TryGetValue(req.SectorId, out LostSectorData? progress))
        {
            progress = new LostSectorData();
            user.LostSectorData.Add(req.SectorId, progress);
        }

        lock (progress)
        {
            progress.Json = req.Json;
            JsonDb.Save();
        }

        await WriteDataAsync(response);
    }
}
