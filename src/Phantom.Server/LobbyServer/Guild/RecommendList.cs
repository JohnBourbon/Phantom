using Phantom.Server.Services;

namespace Phantom.Server.LobbyServer.Guild;

[GameRequest("/guild/recommendlist")]
public class GetRecommendList : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqRecommendGuildList>();
        GetUser();
        ResRecommendGuildList response = new();
        response.Guilds.Add(GuildService.Discover("").Select(GuildResponse.CreateSummary));
        await WriteDataAsync(response);
    }
}

[GameRequest("/guild/search")]
public class SearchGuild : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqSearchGuildList>();
        GetUser();
        var response = new ResSearchGuildList();
        response.Guilds.Add(GuildService.Discover(request.Search).Select(GuildResponse.CreateSummary));
        await WriteDataAsync(response);
    }
}
