using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Character;

[GameRequest("/character/synchrodevice/addslot")]
public class SynchroAddSlot : LobbyMessage
{
    private const int SlotPrice = 500;

    protected override async Task HandleAsync()
    {
        ReqSynchroAddSlot req = await ReadData<ReqSynchroAddSlot>();
        User user = GetUser();
        ResSynchroAddSlot response = new();

        lock (user)
        {
            bool changed = user.EnsureSynchroSlots();
            var slot = user.SynchroSlots.FirstOrDefault(slot => slot.Slot == req.Slot);
            if (slot == null && req.Slot == user.GetNextSynchroSlot() &&
                user.SubtractCurrency(CurrencyType.FreeCash, SlotPrice))
            {
                slot = user.UnlockAdditionalSynchroSlot(req.Slot);
                changed = true;
            }

            if (slot != null)
            {
                response.Slot = new NetSynchroSlot
                {
                    Csn = slot.CharacterSerialNumber,
                    Slot = slot.Slot,
                    AvailableRegisterAt = slot.AvailableAt
                };
            }

            foreach (var currency in user.Currency)
                response.Currencies.Add(new NetUserCurrencyData { Type = (int)currency.Key, Value = currency.Value });

            if (changed)
                JsonDb.Save();
        }

        await WriteDataAsync(response);
    }
}
