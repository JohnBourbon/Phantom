using Phantom.Server.Services;

namespace Phantom.Server.LobbyServer.Guild;

[GameRequest("/guild/get")]
public class GetGuild : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqGetGuild>();
        var player = GetUser();
        var guild = request.Gsn == 0
            ? GuildService.FindMembership(player.ID)
            : GuildService.FindByNumber(request.Gsn);

        var response = new ResGetGuild { IsSimple = request.IsSimple };
        if (guild is not null)
        {
            response.Guild = GuildResponse.CreateDetails(guild);
            response.Members.Add(GuildResponse.CreateMembers(GameContext, guild));
        }

        await WriteDataAsync(response);
    }
}

[GameRequest("/guild/publicinfo")]
public class GetGuildPublicInfo : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqGetGuildPublicInfo>();
        GetUser();
        var response = new ResGetGuildPublicInfo();
        if (GuildService.FindByNumber(request.Gsn) is { } guild)
        {
            response.Guild = GuildResponse.CreateDetails(guild);
            response.Members.Add(GuildResponse.CreateMembers(GameContext, guild));
        }

        await WriteDataAsync(response);
    }
}
