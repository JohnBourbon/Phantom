using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Outpost;

[GameRequest("/Outpost/MoveBuilding")]
public class MoveBuilding : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqMoveBuilding req = await ReadData<ReqMoveBuilding>();
        User user = GetUser();

        lock (user)
        {
            if (req.SrcPositionId != req.DstPositionId &&
                req.SrcPositionId > 0 &&
                OutpostLayout.IsEditableSlot(user, req.DstPositionId))
            {
                OutpostLayout.EnsureInitialized(user);
                var source = user.OutpostBuildings.FirstOrDefault(building => building.SlotId == req.SrcPositionId);
                var destination = user.OutpostBuildings.FirstOrDefault(building => building.SlotId == req.DstPositionId);

                if (CanMove(source) && (destination == null ||
                    (OutpostLayout.IsEditableSlot(user, req.SrcPositionId) && CanMove(destination))))
                {
                    source!.SlotId = req.DstPositionId;
                    if (destination != null)
                        destination.SlotId = req.SrcPositionId;
                    JsonDb.Save();
                }
            }
        }

        await WriteDataAsync(new ResMoveBuilding());
    }

    private static bool CanMove(NetUserOutpostData? building) =>
        building is { IsDone: true } && !OutpostLayout.IsFixedBuilding(building.BuildingId);
}
