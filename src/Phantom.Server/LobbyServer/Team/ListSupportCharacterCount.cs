namespace Phantom.Server.LobbyServer.Team;

[GameRequest("/team/support-character/list-used-count")]
public class ListSupportCharacterCount : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqListSupportCharacterUsedCount req = await ReadData<ReqListSupportCharacterUsedCount>();

        var user = GetUser();
        ResListSupportCharacterUsedCount response;
        lock (user)
            response = SupportCharacterUsage.List(user, req.TeamTypeList);
        await WriteDataAsync(response);
    }
}
