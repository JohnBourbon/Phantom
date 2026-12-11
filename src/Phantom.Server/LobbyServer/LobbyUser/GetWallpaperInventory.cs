using Phantom.Server.Data;
namespace Phantom.Server.LobbyServer.LobbyUser;

[GameRequest("/user/getwallpaperinventory")]
public class GetWallpaperInventory : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqGetWallpaperInventory req = await ReadData<ReqGetWallpaperInventory>();

        // Prepare the response
        ResGetWallpaperInventory r = new();

        // Every live wallpaper is owned, skill cutscenes included.
        List<int> wallpaperIds = [.. GameData.Instance.LiveWallpaperTable.Keys];

        // Add the filtered wallpaper IDs to the LivewallpaperIds field
        r.LivewallpaperIds.AddRange(wallpaperIds);

        // Send the response back
        await WriteDataAsync(r);
    }
}
