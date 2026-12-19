using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Character;

[GameRequest("/character/SynchroDevice/Change")]
public class ChangeSynchroDevice : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqSynchroChange req = await ReadData<ReqSynchroChange>();
        User user = GetUser();

        ResSynchroChange response = new();

        lock (user)
        {
            var foundation = user.Characters.OrderByDescending(character => character.Level).Take(5).ToArray();
            if (!user.SynchroDeviceUpgraded && foundation.Length == 5 &&
                foundation.All(character => character.Level == 200))
            {
                user.EnsureSynchroSlots();
                user.SynchroFoundationCharacters = foundation.Select(character => character.Csn).ToList();
                user.SynchroDeviceUpgraded = true;
                JsonDb.Save();
            }

            if (user.SynchroDeviceUpgraded)
            {
                foreach (var character in foundation)
                {
                    response.Characters.Add(new NetUserCharacterData
                    {
                        Default = new()
                        {
                            Csn = character.Csn,
                            Skill1Lv = character.Skill1Lvl,
                            Skill2Lv = character.Skill2Lvl,
                            CostumeId = character.CostumeId,
                            Lv = user.GetCharacterLevel(character.Csn, character.Level),
                            Grade = character.Grade,
                            Tid = character.Tid,
                            UltiSkillLv = character.UltimateLevel
                        },
                        IsSynchro = user.GetSynchro(character.Csn)
                    });
                }

                foreach (var slot in user.SynchroSlots)
                    response.Slots.Add(new NetSynchroSlot { Slot = slot.Slot, AvailableRegisterAt = slot.AvailableAt, Csn = slot.CharacterSerialNumber });
            }
        }

        await WriteDataAsync(response);
    }
}
