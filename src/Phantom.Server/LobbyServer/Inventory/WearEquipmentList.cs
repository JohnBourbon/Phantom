using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Inventory;

[GameRequest("/inventory/wearequipmentlist")]
public class WearEquipmentList : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqWearEquipmentList>();
        var user = GetUser();
        var response = new ResWearEquipmentList();

        lock (user)
        {
            Dictionary<long, DbItemData> changed = [];
            foreach (var isn in req.IsnList.Distinct())
                EquipmentTransfer.Equip(user, isn, req.Csn, changed);

            foreach (var item in user.Items.Where(item => item.Csn == req.Csn && item.Csn != 0))
                changed.TryAdd(item.Isn, item);

            response.Items.AddRange(changed.Values.Select(NetUtils.ToNet));
            foreach (var isn in req.IsnList.Distinct().Where(isn => !changed.ContainsKey(isn)))
                response.Items.Add(new NetUserItemData { Isn = isn, Count = 0 });

            JsonDb.Save();
        }

        await WriteDataAsync(response);
    }
}
