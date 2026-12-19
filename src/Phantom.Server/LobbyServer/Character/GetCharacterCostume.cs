using Phantom.Server.Data;

namespace Phantom.Server.LobbyServer.Character;

[GameRequest("/character/costume/get")]
public class GetCharacterCostume : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqGetCharacterCostumeData req = await ReadData<ReqGetCharacterCostumeData>();

        ResGetCharacterCostumeData response = new();

        // Return costumes acquired by this account.
        response.CostumeIds.AddRange(GetUser().CostumeList.Distinct());

        await WriteDataAsync(response);
    }
}
