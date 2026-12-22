using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Event.Minigame.IsLandBreaker;

[GameRequest("/event/minigame/islandbreaker/seen/save")]
public class SeenSave : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqSaveMiniGameIslandBreakerSeenContent req = await ReadData<ReqSaveMiniGameIslandBreakerSeenContent>();
        User user = GetUser();
        ResSaveMiniGameIslandBreakerSeenContent response = new();

        if (user.IsLandBreakerDatas.TryGetValue(req.IslandBreakerId, out var isLandData))
        {
            isLandData.SeenCharacterIds.AddRangeUnique(req.SeenCharacterIds.Where(id => isLandData.CharacterStatistics.ContainsKey(id)).ToList());
            isLandData.SeenImageIds.AddRangeUnique(req.SeenImageIds.Where(id => isLandData.Album.ContainsKey(id)).ToList());
        }

        // TODO
        JsonDb.Save();
        await WriteDataAsync(response);
    }
}