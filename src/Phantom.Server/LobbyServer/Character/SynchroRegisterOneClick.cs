using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Character;

[GameRequest("/character/synchrodevice/registoneclick")]
public class SynchroRegisterOneClick : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqSynchroRegisterOneClick>();
        var user = GetUser();
        var response = new ResSynchroRegisterOneClick { IsSynchro = true };

        lock (user)
        {
            bool changed = false;
            foreach (var requested in request.Slots)
            {
                var slot = user.SynchroSlots.FirstOrDefault(entry => entry.Slot == requested.Slot);
                if (slot != null)
                    changed |= user.TryRegisterSynchro(slot, requested.Csn);
            }

            if (changed)
                JsonDb.Save();

            foreach (var slot in user.SynchroSlots.OrderBy(slot => slot.Slot))
            {
                response.Slots.Add(new NetSynchroSlot
                {
                    Slot = slot.Slot,
                    AvailableRegisterAt = slot.AvailableAt,
                    Csn = slot.CharacterSerialNumber
                });

                if (user.GetCharacterBySerialNumber(slot.CharacterSerialNumber) is not { } character)
                    continue;

                response.Characters.Add(new NetUserCharacterDefaultData
                {
                    Csn = character.Csn,
                    CostumeId = character.CostumeId,
                    Grade = character.Grade,
                    Lv = character.Level,
                    Skill1Lv = character.Skill1Lvl,
                    Skill2Lv = character.Skill2Lvl,
                    Tid = character.Tid,
                    UltiSkillLv = character.UltimateLevel
                });
            }
        }

        await WriteDataAsync(response);
    }
}
