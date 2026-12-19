using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.LobbyUser.Mail;

[GameRequest("/mail/deletereadmail")]
public class DeleteReadMail : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqDeleteReadMail req = await ReadData<ReqDeleteReadMail>();
        User user = GetUser();
        ResDeleteReadMail response = new();
        lock (user)
        {
            var keysToRemove = user.MailDatas.Where(x =>
                x.Value.State == 2 || (x.Value.State == 1 && !x.Value.HasReward))
                .Select(x => x.Key).ToList();
            foreach (var key in keysToRemove)
                user.MailDatas.Remove(key);
            JsonDb.Save();
        }
        await WriteDataAsync(response);
    }
}
