using Phantom.Server.Models;
using Phantom.Server.Services;

namespace Phantom.Server.LobbyServer.Guild;

[GameRequest("/guild/create")]
public class CreateGuild : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqCreateGuild>();
        var player = GetUser();
        var result = GuildService.Create(player.ID, request.Name, GuildAdmission.Open, request.Emblem, request.Locale);

        var response = new ResCreateGuild();
        if (result.Value is { } created)
        {
            response.Guild = GuildResponse.CreateDetails(created);
            response.Members.Add(GuildResponse.CreateMembers(GameContext, created));
        }
        else
        {
            response.Result = result.Error switch
            {
                "name_taken" => CreateGuildResult.ExistName,
                "already_in_guild" => CreateGuildResult.AlreadyJoin,
                _ => CreateGuildResult.Inappropriate
            };
        }

        await WriteDataAsync(response);
    }
}
