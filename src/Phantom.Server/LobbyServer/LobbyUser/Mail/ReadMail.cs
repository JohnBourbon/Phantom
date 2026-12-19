using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.LobbyUser.Mail;

[GameRequest("/mail/read")]
public class ReadMail : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqReadMail req = await ReadData<ReqReadMail>();
        User user = GetUser();
        ResReadMail response = new();        

        lock (user)
        {
            if (user.MailDatas.TryGetValue(req.Msn, out var mail) && mail.Type == req.Type && mail.State == 0)
            {
                mail.State = 1;
                JsonDb.Save();
            }
        }
        await WriteDataAsync(response);
    }
}
