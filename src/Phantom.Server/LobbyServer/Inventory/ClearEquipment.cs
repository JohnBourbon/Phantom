using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Inventory;

[GameRequest("/inventory/clearequipment")]
public class ClearEquipment : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqClearEquipment req = await ReadData<ReqClearEquipment>();
        User user = GetUser();

        ResClearEquipment response = new();

        lock (user)
        {
            var item = user.Items.FirstOrDefault(item => item.Isn == req.Isn);
            if (item != null)
            {
                if (req.Csn != 0 && item.Csn == req.Csn && !EquipmentTransfer.IsOverload(user, item))
                {
                    item.Csn = 0;
                    item.Position = 0;
                    JsonDb.Save();
                }

                response.Item = NetUtils.ToNet(item);
            }
        }

        await WriteDataAsync(response);
    }
}
