using Phantom.Server.Services;

namespace Phantom.Server.LobbyServer.Guild;

[GameRequest("/guild/updatenotice")]
public class UpdateNotice : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqUpdateGuildNotice>();
        var result = GuildService.UpdateNotice(request.Gsn, GetUser().ID, request.Notice);
        await WriteDataAsync(new ResUpdateGuildNotice
        {
            Result = result.Error switch
            {
                "not_member" => SetGuildNoticeResult.NotMember,
                "insufficient_role" => SetGuildNoticeResult.Forbidden,
                null => SetGuildNoticeResult.Okay,
                _ => SetGuildNoticeResult.Inappropriate
            }
        });
    }
}
