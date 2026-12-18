using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.LobbyUser;

[GameRequest("/User/GetWallpaper")]
public class GetWallpaper : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqGetWallpaper req = await ReadData<ReqGetWallpaper>();
        ResGetWallpaper response = new();
        User user = GetUser();


        response.WallpaperList.AddRange(user.WallpaperList.Where(wallpaper => LobbyWallpaperAccess.CanUse(user, wallpaper)));
        response.WallpaperPlaylistList.AddRange(user.WallpaperPlaylistList);
        response.WallpaperJukeboxList.AddRange(user.WallpaperJukeboxList);
        response.WallpaperBackgroundList.AddRange(user.WallpaperBackground);
        response.WallpaperFavoriteList.AddRange(user.WallpaperFavoriteList);
        response.OwnedLobbyDecoBackgroundIdList.AddRange(user.LobbyDecoBackgroundList);

        response.JukeboxIdList.AddRange(JukeboxUtils.GetUnlockedSongs(user));

        await WriteDataAsync(response);
    }
}
