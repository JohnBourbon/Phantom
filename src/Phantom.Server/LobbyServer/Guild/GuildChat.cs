using Phantom.Server.Services;

namespace Phantom.Server.LobbyServer.Guild;

[GameRequest("/guild/chat/get")]
public class GetGuildChat : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqGetGuildChatList>();
        var result = GuildService.GetChat(GetUser().ID, request.LatestMessageId);
        var response = new ResGetGuildChatList { Result = GetGuildChatListResult.NotMember };
        if (result.Error is null)
        {
            var (guild, messages) = result.Value;
            response.Result = GetGuildChatListResult.Success;
            response.MemberList.Add(GuildResponse.CreateMembers(GameContext, guild));
            foreach (var message in messages)
            {
                if (message.Deleted)
                {
                    response.DeletedMessageIdList.Add(message.Id);
                    continue;
                }

                response.ChatList.Add(new NetGuildChatData
                {
                    Usn = (long)message.Sender,
                    MessageId = message.Id,
                    Message = message.Text,
                    CreatedAt = message.CreatedAt
                });
            }
        }
        await WriteDataAsync(response);
    }
}

[GameRequest("/guild/chat/send")]
public class SendGuildChat : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqSendGuildChat>();
        var result = GuildService.SendChat(GetUser().ID, request.Message);
        await WriteDataAsync(new ResSendGuildChat
        {
            Result = result.Error switch
            {
                null => GuildChatSendResult.Success,
                "not_member" => GuildChatSendResult.NotMember,
                _ => GuildChatSendResult.Inappropriate
            }
        });
    }
}

[GameRequest("/guild/chat/delete")]
public class DeleteGuildChat : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqDeleteGuildChat>();
        var result = GuildService.DeleteChat(GetUser().ID, request.MessageId);
        await WriteDataAsync(new ResDeleteGuildChat
        {
            Result = result.Error switch
            {
                null => DeleteGuildChatResult.Success,
                "not_member" => DeleteGuildChatResult.NotMember,
                _ => DeleteGuildChatResult.Forbidden
            }
        });
    }
}

[GameRequest("/guild/getlog")]
public class GetGuildLog : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqGetGuildLog>();
        var result = GuildService.GetLogs(request.Gsn, GetUser().ID);
        var response = new ResGetGuildLog { Result = GetGuildLogResult.NotMember };
        if (result.Value is { } entries)
        {
            response.Result = GetGuildLogResult.Ok;
            foreach (var entry in entries)
            {
                var log = new NetGuildLog
                {
                    Seq = entry.Sequence,
                    Id = entry.Key == "GUILD_JOIN_MESSAGE_COMPLITE" ? "GUILD_JOURNAL_JOIN" : entry.Key,
                    CreatedAt = entry.CreatedAt
                };
                var arguments = entry.Arguments ?? [new(entry.Player)];
                log.Arguments.AddRange(arguments.Select(argument => new NetGuildLogArgs
                {
                    Value = argument.Value,
                    IsLocaleKey = argument.IsLocaleKey
                }));
                response.Logs.Add(log);
            }
        }
        await WriteDataAsync(response);
    }
}
