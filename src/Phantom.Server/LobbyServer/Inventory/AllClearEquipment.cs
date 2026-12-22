using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Inventory;

[GameRequest("/inventory/allclearequipment")]
public class AllClearEquipment : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqAllClearEquipment req = await ReadData<ReqAllClearEquipment>();
        User user = GetUser();

        ResAllClearEquipment response = new()
        {
            Csn = req.Csn
        };

        lock (user)
        {
            foreach (var item in user.Items.Where(item => req.Csn != 0 && item.Csn == req.Csn))
            {
                if (!EquipmentTransfer.IsOverload(user, item))
                {
                    item.Csn = 0;
                    item.Position = 0;
                }

                response.Items.Add(NetUtils.ToNet(item));
            }

            JsonDb.Save();
        }

        await WriteDataAsync(response);
    }
}
