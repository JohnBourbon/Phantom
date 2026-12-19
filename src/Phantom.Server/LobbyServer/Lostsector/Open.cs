using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Lostsector;

[GameRequest("/lostsector/open")]
public class Open : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqOpenLostSector req = await ReadData<ReqOpenLostSector>();
        User user = GetUser();

        ResOpenLostSector response = new();

        if (!user.LostSectorData.ContainsKey(req.SectorId))
            user.LostSectorData.Add(req.SectorId, new LostSectorData()
            {
                IsOpen = true
            });

        LostSectorData val = user.LostSectorData[req.SectorId];
        response.Lostsector = GetLostSectorData.CreateSectorState(req.SectorId, val);

        JsonDb.Save();
        await WriteDataAsync(response);
    }
}
