using Phantom.Server.Services;

namespace Phantom.Server.LobbyServer.Guild;

[GameRequest("/Guild/ChangeMaster")]
public class ChangeGuildMaster : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqChangeGuildMaster>();
        var result = GuildService.TransferLeadership(request.Gsn, GetUser().ID,
            request.TargetUsn > 0 ? (ulong)request.TargetUsn : 0);
        await WriteDataAsync(new ResChangeGuildMaster
        {
            Result = result.Error is null ? ChangeGuildMasterResult.Success : ChangeGuildMasterResult.TargetUserNotExist
        });
    }
}

[GameRequest("/guild/changemanager")]
public class ChangeGuildManager : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqChangeGuildManager>();
        var result = GuildService.ChangeManager(request.Gsn, GetUser().ID,
            request.TargetUsn > 0 ? (ulong)request.TargetUsn : 0);
        await WriteDataAsync(new ResChangeGuildManager
        {
            Result = result.Error is null ? ChangeGuildManagerResult.Ok : ChangeGuildManagerResult.TargetUserNotExist
        });
    }
}

[GameRequest("/guild/kickmember")]
public class KickGuildMember : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqKickGuildMember>();
        var result = GuildService.KickMember(request.Gsn, GetUser().ID,
            request.TargetUsn > 0 ? (ulong)request.TargetUsn : 0);
        await WriteDataAsync(new ResKickGuildMember
        {
            Result = result.Error switch
            {
                null => KickGuildMemberResult.Ok,
                "not_member" or "member_not_found" => KickGuildMemberResult.NotMember,
                _ => KickGuildMemberResult.Forbidden
            }
        });
    }
}
