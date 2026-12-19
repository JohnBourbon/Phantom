using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Event.Minigame.Lycoris;

[GameRequest("/event/minigame/lycoris/upgradeskill")]
public class UpgradeLycoris : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqMiniGameLycorisUpgradeSkill>();
        var user = GetUser();
        ResMiniGameLycorisUpgradeSkill response;
        lock (user)
        {
            response = LycorisGame.Upgrade(user, req.EventId, req.SkillId);
            JsonDb.Save();
        }
        await WriteDataAsync(response);
    }
}
