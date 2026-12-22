using Google.Protobuf;
using Phantom.Server.Database;
using Phantom.Server.Services;

namespace Phantom.Server.LobbyServer.Friend;

public abstract class FriendMessage<TRequest, TResponse> : LobbyMessage
    where TRequest : IMessage, new()
    where TResponse : IMessage, new()
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<TRequest>();
        var user = GetUser();
        var guildNames = GuildService.MemberNames();
        TResponse response;
        lock (user)
        {
            response = JsonDb.ReadFriends(context => Handle(new FriendService(user, context, guildNames), request));
        }
        await WriteDataAsync(response);
    }

    private protected abstract TResponse Handle(FriendService service, TRequest request);

    protected static ulong Target(long fusn) => fusn > 0 ? (ulong)fusn : 0;
}

[GameRequest("/friend/get")]
public sealed class GetFriends : FriendMessage<ReqGetFriendData, ResGetFriendData>
{
    private protected override ResGetFriendData Handle(FriendService service, ReqGetFriendData request)
        => service.Get();
}

[GameRequest("/friend/search")]
public sealed class SearchFriends : FriendMessage<ReqSearchFriendList, ResSearchFriendList>
{
    private protected override ResSearchFriendList Handle(FriendService service, ReqSearchFriendList request)
        => new() { Users = { service.Find(request.Search.Trim()) } };
}

[GameRequest("/friend/recommend")]
public sealed class RecommendFriends : FriendMessage<ReqRecommendFriendList, ResRecommendFriendList>
{
    private protected override ResRecommendFriendList Handle(FriendService service, ReqRecommendFriendList request)
        => new() { Users = { service.Find() } };
}

[GameRequest("/Friend/SendRequest")]
public sealed class RequestFriend : FriendMessage<ReqRequestFriend, ResRequestFriend>
{
    private protected override ResRequestFriend Handle(FriendService service, ReqRequestFriend request)
        => new() { Result = service.Request(Target(request.Fusn)) };
}

[GameRequest("/friend/accept")]
public sealed class AcceptFriend : FriendMessage<ReqAcceptFriend, ResAcceptFriend>
{
    private protected override ResAcceptFriend Handle(FriendService service, ReqAcceptFriend request)
        => service.Accept(Target(request.Fusn), request.IsAccept);
}

[GameRequest("/friend/allaccept")]
public sealed class AcceptAllFriends : FriendMessage<ReqAllAcceptFriend, ResAllAcceptFriend>
{
    private protected override ResAllAcceptFriend Handle(FriendService service, ReqAllAcceptFriend request)
    {
        service.AcceptAll(request.IsAccept);
        return new();
    }
}

[GameRequest("/friend/cancelrequest")]
public sealed class CancelFriendRequest : FriendMessage<ReqCancelRequestFriend, ResCancelRequestFriend>
{
    private protected override ResCancelRequestFriend Handle(FriendService service, ReqCancelRequestFriend request)
        => new() { Result = service.Cancel(Target(request.Fusn)) };
}

[GameRequest("/friend/delete")]
public sealed class DeleteFriend : FriendMessage<ReqDeleteFriend, ResDeleteFriend>
{
    private protected override ResDeleteFriend Handle(FriendService service, ReqDeleteFriend request)
        => new() { Result = service.Delete(Target(request.Fusn)) };
}

[GameRequest("/friend/deletelist")]
public sealed class DeleteFriends : FriendMessage<ReqDeleteFriendList, ResDeleteFriendList>
{
    private protected override ResDeleteFriendList Handle(FriendService service, ReqDeleteFriendList request)
    {
        service.DeleteAll(request.DeleteList.Select(Target));
        return new();
    }
}

[GameRequest("/friend/addblacklist")]
public sealed class BlockFriend : FriendMessage<ReqAddBlacklist, ResAddBlacklist>
{
    private protected override ResAddBlacklist Handle(FriendService service, ReqAddBlacklist request)
        => new() { Result = service.Block(Target(request.BlackUsn)) };
}

[GameRequest("/Friend/ClearBlacklist")]
public sealed class UnblockFriend : FriendMessage<ReqClearBlacklist, ResClearBlacklist>
{
    private protected override ResClearBlacklist Handle(FriendService service, ReqClearBlacklist request)
        => new() { Result = service.Unblock(Target(request.ClearUsn)) };
}

[GameRequest("/friend/sendfriendship")]
public sealed class SendFriendPoints : FriendMessage<ReqSendFriendshipPoint, ResSendFriendshipPoint>
{
    private protected override ResSendFriendshipPoint Handle(FriendService service, ReqSendFriendshipPoint request)
        => new() { Result = service.Send(Target(request.Fusn)) };
}

[GameRequest("/friend/obtainfriendship")]
public sealed class ObtainFriendPoints : FriendMessage<ReqObtainFriendshipPoint, ResObtainFriendshipPoint>
{
    private protected override ResObtainFriendshipPoint Handle(FriendService service, ReqObtainFriendshipPoint request)
        => new() { Result = service.Obtain(Target(request.Fusn)) };
}

[GameRequest("/friend/allfriendship")]
public sealed class ExchangeFriendPoints : FriendMessage<ReqAllFriendshipPoint, ResAllFriendshipPoint>
{
    private protected override ResAllFriendshipPoint Handle(FriendService service, ReqAllFriendshipPoint request)
        => service.SendAndObtainAll();
}
