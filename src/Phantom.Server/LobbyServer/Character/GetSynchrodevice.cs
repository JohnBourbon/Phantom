using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Character;

[GameRequest("/character/synchrodevice/get")]
public class GetSynchrodevice : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqGetSynchroData req = await ReadData<ReqGetSynchroData>();
        User user = GetUser();

        SynchroSlot[] slots;
        lock (user)
        {
            if (user.EnsureSynchroSlots())
                JsonDb.Save();
            slots = user.SynchroSlots.OrderBy(slot => slot.Slot).ToArray();
        }

        List<CharacterModel> highestLevelCharacters = [.. user.Characters.OrderByDescending(x => x.Level).Take(5)];

        ResGetSynchroData response = new()
        {
            Synchro = new NetUserSynchroData()
        };

        foreach (CharacterModel? item in highestLevelCharacters)
        {
            response.Synchro.StandardCharacters.Add(new NetUserCharacterData() { Default = new() { Csn = item.Csn, Skill1Lv = item.Skill1Lvl, Skill2Lv = item.Skill2Lvl, CostumeId = item.CostumeId, Lv = item.Level, Grade = item.Grade, Tid = item.Tid, UltiSkillLv = item.UltimateLevel }, IsSynchro = user.GetSynchro(item.Csn) });
        }

        foreach (SynchroSlot item in slots)
        {
            response.Synchro.Slots.Add(new NetSynchroSlot() { Slot = item.Slot, AvailableRegisterAt = 1, Csn = item.CharacterSerialNumber });
        }

        response.Synchro.SynchroMaxLv = user.GetSynchroMaxLevel();
        response.Synchro.SynchroLv = user.GetSynchroLevel();
        response.Synchro.IsChanged = user.SynchroDeviceUpgraded;

        await WriteDataAsync(response);
    }
}
