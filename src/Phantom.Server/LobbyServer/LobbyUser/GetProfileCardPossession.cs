using Google.Protobuf;
using Phantom.Server.Data;
using Phantom.Server.Protos.ProfileCard;

namespace Phantom.Server.LobbyServer.LobbyUser;

[GameRequest("/ProfileCard/Possession/Get")]
public class GetProfileCardPossession : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqProfileCardObjectList>();
        var user = GetUser();

        ResProfileCardObjectList response = new();

        foreach (var card in GameData.Instance.ProfileCardObjectTable.Values)
        {
            switch (card.ObjectType)
            {
                case ObjectType.BackGround:
                    response.BackgroundIds.Add(card.Id);
                    break;
                case ObjectType.Sticker:
                    response.StickerIds.Add(card.Id);
                    break;
                default:
                    break;
            }
        }

        var bookmarks = new ProfileCardBookmarkFields();
        lock (user)
            bookmarks.BookmarkedIds.AddRange(user.ProfileCardBookmarks.Order());
        response.MergeFrom(bookmarks.ToByteString());
        await WriteDataAsync(response);
    }
}
