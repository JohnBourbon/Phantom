using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Inventory;

[GameRequest("/inventory/wearequipment")]
public class WearEquipment : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqWearEquipment>();
        var user = GetUser();
        var response = new ResWearEquipment();

        lock (user)
        {
            Dictionary<long, DbItemData> changed = [];
            EquipmentTransfer.Equip(user, req.Isn, req.Csn, changed);
            response.Items.AddRange(changed.Values.Select(NetUtils.ToNet));
            JsonDb.Save();
        }

        await WriteDataAsync(response);
    }
}
