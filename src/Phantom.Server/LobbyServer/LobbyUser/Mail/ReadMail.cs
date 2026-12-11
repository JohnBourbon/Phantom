using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.LobbyUser.Mail;

[GameRequest("/mail/read")]
public class ReadMail : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqReadMail req = await ReadData<ReqReadMail>();
        //User user = GetUser();
        ResReadMail response = new();        

        //TODO
        await WriteDataAsync(response);
    }
}