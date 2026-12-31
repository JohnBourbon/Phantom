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
        var layout = user?.ProfileCardDecoration;
        await WriteDataAsync(new ResProfileCardDecorationLayout
        {
            Layout = layout is { BackgroundId: not 0 } ? layout : new ProfileCardDecorationLayout
            {
                BackgroundId = 301001,
                ShowCharacterSpine = true
            }
        });
    }
}
