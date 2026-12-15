using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Lostsector;

[GameRequest("/lostsector/savefieldobject")]
public class SaveFieldObject : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqSaveLostSectorFieldObject req = await ReadData<ReqSaveLostSectorFieldObject>();
        User user = GetUser();

        ResSaveLostSectorFieldObject response = new();

        LostSectorData progress = user.LostSectorData[req.SectorId];
        lock (progress)
        {
            progress.Objects[req.Object.PositionId] = req.Object;
            if (req.Object.PositionId.Length != 0)
                progress.TeamPositions.Clear();

            JsonDb.Save();
        }

        await WriteDataAsync(response);
    }
}
