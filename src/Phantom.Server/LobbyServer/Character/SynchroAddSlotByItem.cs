using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Character;

[GameRequest("/character/synchrodevice/addslotbyitem")]
public class SynchroAddSlotByItem : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqSynchroAddSlotByItem req = await ReadData<ReqSynchroAddSlotByItem>();
        User user = GetUser();
        ResSynchroAddSlotByItem response = new();

        lock (user)
        {
            var item = user.Items.FirstOrDefault(item => item.Isn == req.Isn && item.Count > 0);
            if (item != null &&
                GameData.Instance.ConsumableItems.TryGetValue(item.ItemType, out var material) &&
                material.ItemSubType == ItemSubType.SynchroSlotOpenMaterial)
            {
                user.EnsureSynchroSlots();
                var slot = user.UnlockAdditionalSynchroSlot(user.GetNextSynchroSlot());
                item.Count--;
                response.Slot = new NetSynchroSlot { Slot = slot.Slot };
                response.Item = new NetUserItemData { Isn = item.Isn, Tid = item.ItemType, Count = item.Count };
                JsonDb.Save();
            }
        }

        await WriteDataAsync(response);
    }
}
