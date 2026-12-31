using Phantom.Server.LobbyServer.LobbyUser.ProfileCard;

namespace Phantom.Server.LobbyServer.LobbyUser;

// The 155 client reads the representative preset using the same request and layout fields.
[GameRequest("/ProfileCard/DecorationLayout/Get", "/ProfileCard/Preset/GetRepresentative")]
public class GetProfileDecoration : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqProfileCardDecorationLayout req = await ReadData<ReqProfileCardDecorationLayout>();
        var user = req.TargetUsn switch
        {
            0 => GetUser(),
            > 0 => GetUser((ulong)req.TargetUsn),
            _ => null
        };
        await WriteDataAsync(new ResProfileCardDecorationLayout { Layout = ProfileCardPresets.GetRepresentative(user) });
    }
}
