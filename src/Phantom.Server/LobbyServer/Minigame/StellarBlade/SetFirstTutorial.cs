using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Minigame.StellarBlade;

[GameRequest("/arcade/stellar-blade/set-first/tutorial")]
public class SetFirstTutorial : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqArcadeRecordStellarBladeTutorial req = await ReadData<ReqArcadeRecordStellarBladeTutorial>();
        User user = GetUser();
        ResArcadeRecordStellarBladeTutorial response = new();

        if (user.StellarBladeDatas.TryGetValue(req.ArcadeManagerId, out var stellar))
        {           
            stellar.TutorialList.AddRangeUnique(req.TutorialListIds.ToList());
        }

        JsonDb.Save();
        // TODO
        await WriteDataAsync(response);
    }
}