using Phantom.Server.Database;
using Phantom.Server.Services;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Guild;

[GameRequest("/guild/join")]
public class JoinGuild : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqJoinGuild>();
        var actor = GetUser().ID;
        var guild = GuildService.FindByNumber(request.Gsn);
        var response = new ResJoinGuild { Result = JoinGuildResult.UnableJoin };
        if (guild is not null)
        {
            var result = GuildService.Join(guild.Guild.Id, actor);
            response.Result = result.Error switch
            {
                null => result.Value == "pending" ? JoinGuildResult.NeedApproval : JoinGuildResult.Ok,
                "invalid_level" => JoinGuildResult.InvalidLevel,
                "admission_closed" => JoinGuildResult.Reject,
                "guild_full" => JoinGuildResult.Full,
                "already_requested" => JoinGuildResult.AlreadyRequested,
                "already_in_guild" => JoinGuildResult.AlreadyJoined,
                "application_limit_reached" => JoinGuildResult.RequestFull,
                _ => JoinGuildResult.UnableJoin
            };
        }
        await WriteDataAsync(response);
    }
}

[GameRequest("/guild/joinrequestlist")]
public class ListGuildApplications : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqGuildJoinRequestList>();
        var result = GuildService.GetApplications(request.Gsn, GetUser().ID);
        var response = new ResGuildJoinRequestList
        {
            Result = result.Error switch
            {
                null => GuildJoinRequestListResult.Ok,
                "not_member" => GuildJoinRequestListResult.NotMember,
                _ => GuildJoinRequestListResult.Forbidden
            }
        };
        if (result.Value is { } guild)
        {
            foreach (var application in guild.Applications)
            {
                var user = JsonDb.GetUser(application.UserId);
                var account = GameContext.Users.Find(application.UserId);
                if (user is null || account is null || application.UserId > long.MaxValue)
                    continue;

                response.List.Add(new NetGuildJoinRequestData
                {
                    Usn = (long)application.UserId,
                    Nickname = account.Nickname,
                    Lv = user.userPointData.UserLevel,
                    TeamCombat = NetUtils.GetDisplayedTeam(user).TeamCombat,
                    Server = 1001,
                    Icon = user.ProfileIconId,
                    IconPrism = user.ProfileIconIsPrism,
                    Frame = user.ProfileFrame,
                    UserTitleId = user.TitleId
                });
            }
        }
        await WriteDataAsync(response);
    }
}

[GameRequest("/guild/confirmjoinrequest")]
public class ReviewGuildApplication : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqConfirmGuildJoinRequest>();
        var actor = GetUser().ID;
        var access = GuildService.GetApplications(request.Gsn, actor);
        var error = access.Error;
        if (access.Value is { } guild)
        {
            error = request.TargetUsn > 0
                ? GuildService.Review(guild.Guild.Id, actor, (ulong)request.TargetUsn, request.Accept).Error
                : "invalid_target";
        }
        await WriteDataAsync(new ResConfirmGuildJoinRequest
        {
            Accept = request.Accept,
            Result = error switch
            {
                null => ConfirmGuildJoinRequestResult.Ok,
                "not_member" => ConfirmGuildJoinRequestResult.NotMember,
                "already_in_guild" => ConfirmGuildJoinRequestResult.AnotherGuildJoined,
                "guild_full" => ConfirmGuildJoinRequestResult.Full,
                _ => ConfirmGuildJoinRequestResult.Forbidden
            }
        });
    }
}

[GameRequest("/guild/allconfirmjoinrequest")]
public class ReviewAllGuildApplications : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqAllConfirmGuildJoinRequest>();
        var result = GuildService.ReviewAll(request.Gsn, GetUser().ID, request.Accept);
        await WriteDataAsync(new ResAllConfirmGuildJoinRequest
        {
            Accept = request.Accept,
            Result = result.Error switch
            {
                null => AllConfirmGuildJoinRequestResult.Ok,
                "not_member" => AllConfirmGuildJoinRequestResult.NotMember,
                _ => AllConfirmGuildJoinRequestResult.Forbidden
            }
        });
    }
}

[GameRequest("/guild/leave")]
public class LeaveGuild : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqLeaveGuild>();
        var actor = GetUser().ID;
        var guild = GuildService.FindByNumber(request.Gsn);
        var left = guild is not null && GuildService.Leave(guild.Guild.Id, actor).Error is null;
        await WriteDataAsync(new ResLeaveGuild
        {
            Result = left ? LeaveGuildResult.Ok : LeaveGuildResult.MasterCantLeave,
            GuildLeaveAt = left ? DateTime.UtcNow.Ticks : 0
        });
    }
}
