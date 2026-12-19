using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Outpost;

[GameRequest("/outpost/buildingisdone")]
public class SetBuildingDone : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqBuildingIsDone req = await ReadData<ReqBuildingIsDone>();
        User user = GetUser();
        ResBuildingIsDone response = new();

        lock (user)
        {
            OutpostLayout.EnsureInitialized(user);
            var building = user.OutpostBuildings.FirstOrDefault(entry => entry.SlotId == req.PositionId);
            if (building != null)
            {
                if (OutpostLayout.TryComplete(building, DateTime.UtcNow.Ticks))
                    JsonDb.Save();

                if (building.IsDone)
                    response.BuildingId = BuildBuilding.GetConstructionId(building.BuildingId);
            }
        }

        await WriteDataAsync(response);
    }
}
