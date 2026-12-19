using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Character;

[GameRequest("/character/SynchroDevice/Regist")]
public class RegisterSynchroDevice : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqSynchroRegister req = await ReadData<ReqSynchroRegister>();
        User user = GetUser();
        CharacterModel? targetCharacter = user.GetCharacterBySerialNumber(req.Csn);
        ResSynchroRegister response = new();
        lock (user)
        {
            var slot = user.SynchroSlots.FirstOrDefault(entry => entry.Slot == req.Slot);
            if (slot != null && targetCharacter != null && user.TryRegisterSynchro(slot, req.Csn))
            {
                response.IsSynchro = true;
                response.Character = new NetUserCharacterDefaultData()
                {
                    Csn = slot.CharacterSerialNumber,
                    CostumeId = targetCharacter.CostumeId,
                    Grade = targetCharacter.Grade,
                    Lv = user.GetSynchroLevel(),
                    Skill1Lv = targetCharacter.Skill1Lvl,
                    Skill2Lv = targetCharacter.Skill2Lvl,
                    Tid = targetCharacter.Tid,
                    UltiSkillLv = targetCharacter.UltimateLevel
                };
                response.Slot = new NetSynchroSlot() { AvailableRegisterAt = slot.AvailableAt, Csn = slot.CharacterSerialNumber, Slot = slot.Slot };
                JsonDb.Save();
            }
        }

        await WriteDataAsync(response);
    }
}
