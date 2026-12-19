using Google.Protobuf.WellKnownTypes;
using Phantom.Server.Models;
using Phantom.Server.Services;

namespace Phantom.Server.LobbyServer.Guild;

[GameRequest("/guild/updatesettings2")]
public class UpdateGuildSettings : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqUpdateGuildSettings2>();
        var result = GuildService.UpdateSettings(request.Gsn, GetUser().ID, request.Desc, request.Emblem,
            request.Locale, (GuildAdmission)request.JoinType, request.JoinLevel);
        await WriteDataAsync(new ResUpdateGuildSettings2
        {
            Result = result.Error switch
            {
                "not_member" => SetGuildDescResult.NotMember,
                "insufficient_role" => SetGuildDescResult.Forbidden,
                null => SetGuildDescResult.Okay,
                _ => SetGuildDescResult.Inappropriate
            }
        });
    }
}

[GameRequest("/guild/setname")]
public class SetGuildName : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqSetGuildName>();
        var result = GuildService.Rename(request.Gsn, GetUser().ID, request.Name);
        await WriteDataAsync(new ResSetGuildName { Result = GuildManagementResponse.RenameResult(result.Error) });
    }
}

[GameRequest("/guild/setnameforfree")]
public class SetGuildNameForFree : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqSetGuildNameForFree>();
        var result = GuildService.Rename(request.Gsn, GetUser().ID, request.Name);
        await WriteDataAsync(new ResSetGuildNameForFree { Result = GuildManagementResponse.RenameResult(result.Error) });
    }
}

[GameRequest("/Guild/Delete")]
public class DeleteGuild : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqDeleteGuild>();
        var result = GuildService.Disband(request.Gsn, GetUser().ID);
        await WriteDataAsync(new ResDeleteGuild
        {
            Result = result.Error is null ? DeleteGuildResult.Okay : DeleteGuildResult.ActiveMemberLeft,
            GuildLeaveAt = result.Value
        });
    }
}

[GameRequest("/guild/sendmail")]
public class SendGuildMail : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqSendGuildMail>();
        var result = GuildService.SendMail(request.Gsn, GetUser().ID, request.Title, request.Content);
        await WriteDataAsync(new ResSendGuildMail
        {
            Result = result.Error switch
            {
                "not_member" => SetGuildMailResult.NotMember,
                "insufficient_role" => SetGuildMailResult.Forbidden,
                "invalid_title" => SetGuildMailResult.TitleInappropriate,
                "invalid_content" => SetGuildMailResult.ContentInappropriate,
                "cooldown" => SetGuildMailResult.RemainCoolTime,
                null => SetGuildMailResult.Okay,
                _ => SetGuildMailResult.Forbidden
            },
            SendMailAt = Timestamp.FromDateTime(result.Value == default ? DateTime.UnixEpoch : result.Value)
        });
    }
}

internal static class GuildManagementResponse
{
    public static SetGuildNameResult RenameResult(string? error) => error switch
    {
        null => SetGuildNameResult.Okay,
        "name_taken" => SetGuildNameResult.ExistName,
        "invalid_name" => SetGuildNameResult.Inappropriate,
        _ => SetGuildNameResult.EditBan
    };
}
