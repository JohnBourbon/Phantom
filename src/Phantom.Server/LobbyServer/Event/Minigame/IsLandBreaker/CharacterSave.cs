using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Event.Minigame.IsLandBreaker;

[GameRequest("/event/minigame/islandbreaker/character/save")]
public class CharacterSave : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqSaveMiniGameIslandBreakerLastSelectedCharacter req = await ReadData<ReqSaveMiniGameIslandBreakerLastSelectedCharacter>();
        User user = GetUser();
        ResSaveMiniGameIslandBreakerLastSelectedCharacter response = new();

        if (Phantom.Server.Data.GameData.Instance.EventIslandBreakerCharacterTable.ContainsKey(req.CharacterId) &&
            user.IsLandBreakerDatas.TryGetValue(req.IslandBreakerId, out var isLandData))
        {
            isLandData.LastSelectedCharacterId = req.CharacterId;

            isLandData.CharacterStatistics.TryAdd(req.CharacterId, new MiniGameIslandBreakerCharacterStatistics()
            {
                CharacterId = req.CharacterId
            });
        }

        // TODO
        JsonDb.Save();
        await WriteDataAsync(response);
    }
}