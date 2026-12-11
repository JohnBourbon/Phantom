using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Minigame.TTS;

[GameRequest("/MiniGame/TTS/Tutorial/Finish")]
public class TutorialFinish : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqFinishMiniGameTtsTutorial req = await ReadData<ReqFinishMiniGameTtsTutorial>();
        User user = GetUser();
        ResFinishMiniGameTtsTutorial response = new();

        if (user.TTSGameData.TryGetValue(req.EventTtsManagerTableId, out var ttsData))
        {
            ttsData.IsFinishTutorial = true;
        }

        JsonDb.Save();

        await WriteDataAsync(response);
    }
}