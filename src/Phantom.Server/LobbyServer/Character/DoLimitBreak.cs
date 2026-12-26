using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Character;

[GameRequest("/character/upgrade")]
public class DoLimitBreak : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        // Read the incoming request that contains the current CSN and ISN
        ReqCharacterUpgrade req = await ReadData<ReqCharacterUpgrade>(); // Contains csn and isn (read-only)
        User user = GetUser();
        ResCharacterUpgrade response;
        lock (user)
            response = Upgrade(user, req);

        await WriteDataAsync(response);
    }

    private static ResCharacterUpgrade Upgrade(User user, ReqCharacterUpgrade req)
    {
        ResCharacterUpgrade response = new();
        if (req.Count <= 0)
            return response;

        // Get all character data from the game's character table
        List<CharacterRecord> fullchardata = [.. GameData.Instance.CharacterTable.Values];

        CharacterModel targetCharacter = user.GetCharacterBySerialNumber(req.Csn) ?? throw new NullReferenceException();

        // Find the element with the current csn from the request
        CharacterRecord currentCharacter = fullchardata.FirstOrDefault(c => c.Id == targetCharacter.Tid) ?? throw new NullReferenceException();

        if (currentCharacter != null && targetCharacter != null)
        {
            if (currentCharacter.GradeCoreId == 103 || currentCharacter.GradeCoreId == 11 || currentCharacter.GradeCoreId == 201)
            {
                Console.WriteLine("cannot limit break any further!");
                return response;
            }

            // Find a new CSN based on the `NameCode` of the current character and `GradeCoreId + req.Count`
            // For some reason, there is a seperate character for each limit/core break value.
            CharacterRecord? newCharacter = fullchardata.FirstOrDefault(c => c.NameCode == currentCharacter.NameCode && c.GradeCoreId == currentCharacter.GradeCoreId + req.Count);


            if (newCharacter != null)
            {
                DbItemData? bodyItem = user.Items.FirstOrDefault(i => i.Isn == req.Isn);
                if (bodyItem == null || bodyItem.Count < req.Count ||
                    !fullchardata.Any(c => c.NameCode == currentCharacter.NameCode &&
                        c.PieceId > 0 && c.PieceId == bodyItem.ItemType))
                    return response;

                // replace character in DB with new character
                targetCharacter.Grade += req.Count;
                targetCharacter.Tid = newCharacter.Id;

                response.Character = new NetUserCharacterDefaultData()
                {
                    Csn = req.Csn,
                    CostumeId = targetCharacter.CostumeId,
                    Grade = targetCharacter.Grade,
                    Lv = targetCharacter.Level,
                    Skill1Lv = targetCharacter.Skill1Lvl,
                    Skill2Lv = targetCharacter.Skill2Lvl,
                    Tid = targetCharacter.Tid,
                    UltiSkillLv = targetCharacter.UltimateLevel
                };

                // remove spare body item
                user.RemoveItemBySerialNumber(req.Isn, req.Count);
                response.Items.Add(NetUtils.ToNet(bodyItem));

                user.AddTrigger(Trigger.CharacterGradeUpCount, req.Count);
                var grades = GameData.Instance.GradeCoreTable;
                if (grades.TryGetValue(currentCharacter.GradeCoreId, out var previousGrade) &&
                    grades.TryGetValue(newCharacter.GradeCoreId, out var nextGrade) &&
                    nextGrade.Core > previousGrade.Core)
                    user.AddTrigger(Trigger.CharacterCore, nextGrade.Core - previousGrade.Core);
                JsonDb.Save();
            }
        }

        return response;
    }
}
