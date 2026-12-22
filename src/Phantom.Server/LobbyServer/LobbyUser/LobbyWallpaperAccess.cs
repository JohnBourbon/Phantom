using Phantom.Server.Data;

namespace Phantom.Server.LobbyServer.LobbyUser;

internal static class LobbyWallpaperAccess
{
    internal static bool CanUse(User user, LiveWallpaperRecord wallpaper)
    {
        if (wallpaper.LivewallpaperType != Livewallpaper_type.FavoriteItem &&
            wallpaper.ConditionType != Condition_type.FavoriteItem)
            return true;

        var data = GameData.Instance;
        if (!data.FavoriteItemTable.TryGetValue(wallpaper.ConditionId, out var favorite) ||
            favorite.FavoriteType != FavoriteItemType.Favorite ||
            favorite.NameCode != wallpaper.ConditionResourceId)
            return false;

        return user.FavoriteItems.Any(item => item.Tid == favorite.Id && item.Csn > 0 &&
            user.Characters.Any(character => character.Csn == item.Csn &&
                data.CharacterTable.TryGetValue(character.Tid, out var record) &&
                record.NameCode == favorite.NameCode));
    }

    internal static bool CanUse(User user, NetWallpaperData wallpaper) =>
        wallpaper.Type != LiveWallpaperType.Wallpaper ||
        !GameData.Instance.LiveWallpaperTable.TryGetValue(wallpaper.Id, out var record) ||
        CanUse(user, record);
}
