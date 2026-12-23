using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Character;

[GameRequest("/character/synchrodevice/get")]
public class GetSynchrodevice : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetSynchroData>();
        User user = GetUser();
        ResGetSynchroData response = new()
        {
            Synchro = new NetUserSynchroData()
        };

        lock (user)
        {
            if (user.EnsureSynchroSlots())
                JsonDb.Save();

            var synchro = response.Synchro;
            foreach (var character in user.Characters.OrderByDescending(character => character.Level).Take(5))
            {
                synchro.StandardCharacters.Add(new NetUserCharacterData
                {
                    Default = new()
                    {
                        Csn = character.Csn,
                        Skill1Lv = character.Skill1Lvl,
                        Skill2Lv = character.Skill2Lvl,
                        CostumeId = character.CostumeId,
                        Lv = character.Level,
                        Grade = character.Grade,
                        Tid = character.Tid,
                        UltiSkillLv = character.UltimateLevel
                    },
                    IsSynchro = user.GetSynchro(character.Csn)
                });
            }

            foreach (var slot in user.SynchroSlots.OrderBy(slot => slot.Slot))
            {
                synchro.Slots.Add(new NetSynchroSlot
                {
                    Slot = slot.Slot,
                    AvailableRegisterAt = slot.AvailableAt,
                    Csn = slot.CharacterSerialNumber
                });
            }

            synchro.SynchroCharacters.AddRange(user.Characters
                .Where(character => user.GetSynchro(character.Csn))
                .Select(character => (long)character.Csn));
            synchro.SynchroMaxLv = user.GetSynchroMaxLevel();
            synchro.SynchroLv = user.GetSynchroLevel();
            synchro.IsChanged = user.SynchroDeviceUpgraded;
        }

        await WriteDataAsync(response);
    }
}
