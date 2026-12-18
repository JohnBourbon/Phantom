using Phantom.Server.Data;

namespace Phantom.Server.LobbyServer.LobbyUser;

[GameRequest("/user/getwallpaperinventory")]
public class GetWallpaperInventory : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetWallpaperInventory>();
        User user = GetUser();
        ResGetWallpaperInventory response = new();

        response.LivewallpaperIds.AddRange(GameData.Instance.LiveWallpaperTable.Values
            .Where(wallpaper => wallpaper.LivewallpaperType != Livewallpaper_type.SkillCutScene &&
                LobbyWallpaperAccess.CanUse(user, wallpaper))
            .Select(wallpaper => wallpaper.Id));

        await WriteDataAsync(response);
    }
}
