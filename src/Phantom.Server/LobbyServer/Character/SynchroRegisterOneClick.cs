using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Character;

[GameRequest("/character/synchrodevice/registoneclick")]
public class SynchroRegisterOneClick : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqSynchroRegisterOneClick req = await ReadData<ReqSynchroRegisterOneClick>();
        User user = GetUser();
        ResSynchroRegisterOneClick response = new();

        lock (user)
        {
            bool changed = false;
            foreach (NetOneClickSlot requested in req.Slots)
            {
                var slot = user.SynchroSlots.FirstOrDefault(entry => entry.Slot == requested.Slot);
                if (slot != null)
                    changed |= user.TryRegisterSynchro(slot, requested.Csn);
            }

            if (changed)
                JsonDb.Save();
        }

        foreach (SynchroSlot slot in user.SynchroSlots)
        {
            response.Slots.Add(new NetSynchroSlot() { Slot = slot.Slot, AvailableRegisterAt = slot.AvailableAt, Csn = slot.CharacterSerialNumber });
        }

        foreach (SynchroSlot slot in user.SynchroSlots)
        {
            if (slot.CharacterSerialNumber == 0) continue;
            CharacterModel? character = user.GetCharacterBySerialNumber(slot.CharacterSerialNumber);
            if (character == null) continue;
            response.Characters.Add(new NetUserCharacterDefaultData()
            {
                Csn = character.Csn,
                CostumeId = character.CostumeId,
                Grade = character.Grade,
                Lv = user.GetSynchroLevel(),
                Skill1Lv = character.Skill1Lvl,
                Skill2Lv = character.Skill2Lvl,
                Tid = character.Tid,
                UltiSkillLv = character.UltimateLevel
            });
        }

        response.IsSynchro = true;

        await WriteDataAsync(response);
    }
}
