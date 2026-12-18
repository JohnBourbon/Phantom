using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Character;

[GameRequest("/character/costume/set")]
public class SetCharacterCostume : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqSetCharacterCostume req = await ReadData<ReqSetCharacterCostume>();
        User user = GetUser();

        lock (user)
        {
            CharacterModel? character = user.Characters.FirstOrDefault(item => item.Csn == req.Csn);
            if (character == null)
                throw new BadHttpRequestException("Character not owned");

            if (req.CostumeId != 0 &&
                (!GameData.Instance.CharacterCostumeTable.ContainsKey(req.CostumeId) ||
                    !user.CostumeList.Contains(req.CostumeId)))
                throw new BadHttpRequestException("Costume not owned");

            character.CostumeId = req.CostumeId;
            JsonDb.Save();
        }

        await WriteDataAsync(new ResSetCharacterCostume());
    }
}
