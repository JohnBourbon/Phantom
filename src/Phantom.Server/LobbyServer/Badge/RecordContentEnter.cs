using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Badge;

[GameRequest("/badge/record/content")]
public class RecordContentEnter : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqRecordContentEnter>();
        var user = GetUser();

        if (request.ContentType == NetEnteredContentType.Arena)
        {
            lock (user)
            {
                user.ArenaOverviewEnteredUtc = DateTime.UtcNow;
                JsonDb.Save();
            }
        }

        await WriteDataAsync(new ResRecordContentEnter());
    }
}
