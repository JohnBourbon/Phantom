using Google.Protobuf;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.LobbyUser.ProfileCard;

[GameRequest("/ProfileCard/DecorationLayout/Save")]
public class SaveDecorationLayout : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqSaveProfileCardDecorationLayout>();
        var user = GetUser();
        if (req.Layout != null)
        {
            lock (user)
                if (ProfileCardPresets.Save(user, user.RepresentativeProfileCardSlot, req.Layout.ToByteString()))
                    JsonDb.Save();
        }
        await WriteDataAsync(new ResSaveProfileCardDecorationLayout());
    }
}
