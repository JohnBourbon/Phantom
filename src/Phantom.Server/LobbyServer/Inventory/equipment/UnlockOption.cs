using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Inventory;

[GameRequest("/inventory/equipment/unlockoption")]
public class UnlockOption : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqAwakeningUnlockOption>();
        var user = GetUser();

        if (request.Isn > 0 && request.Slot is >= 1 and <= 3)
        {
            lock (user)
            {
                var awakenings = user.EquipmentAwakenings.Where(entry => entry.Isn == request.Isn).ToList();
                foreach (var entry in awakenings)
                {
                    // Clear the lock on both the equipped stats and any pending roll.
                    switch (request.Slot)
                    {
                        case 1:
                            entry.Option.Option1Lock = false;
                            entry.Option.IsOption1DisposableLock = false;
                            break;
                        case 2:
                            entry.Option.Option2Lock = false;
                            entry.Option.IsOption2DisposableLock = false;
                            break;
                        case 3:
                            entry.Option.Option3Lock = false;
                            entry.Option.IsOption3DisposableLock = false;
                            break;
                    }
                }

                if (awakenings.Count > 0)
                    JsonDb.Save();
            }
        }

        await WriteDataAsync(new ResAwakeningUnlockOption());
    }
}
