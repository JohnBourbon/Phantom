using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Protos.ProfileCard;

namespace Phantom.Server.LobbyServer.LobbyUser.ProfileCard;

internal static class ProfileCardPresets
{
    internal static Timestamp EditingBannedUntil() => Timestamp.FromDateTimeOffset(DateTimeOffset.UnixEpoch);

    internal static ProfileCardDecorationLayout GetRepresentative(User? user)
    {
        if (user == null)
            return DefaultLayout();

        lock (user)
        {
            if (user.ProfileCardPresets.TryGetValue(user.RepresentativeProfileCardSlot, out var bytes))
                return ProfileCardDecorationLayout.Parser.ParseFrom(bytes);
            return user.ProfileCardDecoration is { BackgroundId: not 0 } layout ? layout.Clone() : DefaultLayout();
        }
    }

    internal static ProfileCardPresetList GetAll(User user)
    {
        var response = new ProfileCardPresetList
        {
            RepresentativeSlot = user.RepresentativeProfileCardSlot,
            EditingBannedUntil = EditingBannedUntil()
        };
        foreach (var (slot, bytes) in user.ProfileCardPresets.OrderBy(entry => entry.Key))
            response.Presets.Add(new ProfileCardPreset { Slot = slot, Layout = ByteString.CopyFrom(bytes) });

        if (!user.ProfileCardPresets.ContainsKey(response.RepresentativeSlot))
            response.Presets.Insert(0, new ProfileCardPreset
            {
                Slot = response.RepresentativeSlot, Layout = GetRepresentative(user).ToByteString()
            });
        return response;
    }

    internal static bool Save(User user, int slot, ByteString bytes)
    {
        if (slot < 0 || bytes.IsEmpty)
            return false;

        var layout = ProfileCardDecorationLayout.Parser.ParseFrom(bytes);
        if (slot != user.RepresentativeProfileCardSlot &&
            !user.ProfileCardPresets.ContainsKey(user.RepresentativeProfileCardSlot))
        {
            // Keep the pre-preset decoration when the player edits another slot first.
            user.ProfileCardPresets.Add(user.RepresentativeProfileCardSlot, GetRepresentative(user).ToByteArray());
        }
        user.ProfileCardPresets[slot] = bytes.ToByteArray();
        if (slot == user.RepresentativeProfileCardSlot)
            user.ProfileCardDecoration = layout;
        return true;
    }

    internal static bool Select(User user, int slot)
    {
        if (!user.ProfileCardPresets.TryGetValue(slot, out var bytes))
            return false;

        var layout = ProfileCardDecorationLayout.Parser.ParseFrom(bytes);
        user.RepresentativeProfileCardSlot = slot;
        user.ProfileCardDecoration = layout;
        return true;
    }

    private static ProfileCardDecorationLayout DefaultLayout() => new()
    {
        BackgroundId = 301001,
        ShowCharacterSpine = true
    };
}

[GameRequest("/ProfileCard/Preset/GetAll")]
public sealed class GetProfileCardPresets : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<Empty>();
        var user = GetUser();
        ProfileCardPresetList response;
        lock (user)
            response = ProfileCardPresets.GetAll(user);
        await WriteDataAsync(response);
    }
}

[GameRequest("/ProfileCard/EditingBan/Get")]
public sealed class GetProfileCardEditingStatus : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<Empty>();
        _ = GetUser();
        await WriteDataAsync(new ProfileCardEditingStatus { EditingBannedUntil = ProfileCardPresets.EditingBannedUntil() });
    }
}

[GameRequest("/ProfileCard/Preset/Save")]
public sealed class SaveProfileCardPreset : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<SaveProfileCardPresetRequest>();
        var user = GetUser();
        if (request.Preset is { } preset)
        {
            lock (user)
                if (ProfileCardPresets.Save(user, preset.Slot, preset.Layout))
                    JsonDb.Save();
        }
        await WriteDataAsync(new ProfileCardEditingStatus { EditingBannedUntil = ProfileCardPresets.EditingBannedUntil() });
    }
}

[GameRequest("/ProfileCard/Preset/SetRepresentative")]
public sealed class SetRepresentativeProfileCardPreset : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<SetRepresentativeProfileCardPresetRequest>();
        var user = GetUser();
        lock (user)
            if (ProfileCardPresets.Select(user, request.Slot))
                JsonDb.Save();

        await WriteDataAsync(new ProfileCardEditingStatus { EditingBannedUntil = ProfileCardPresets.EditingBannedUntil() });
    }
}

[GameRequest("/ProfileCard/Bookmark/Set")]
public sealed class SetProfileCardBookmark : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<SetProfileCardBookmarkRequest>();
        var user = GetUser();
        if (GameData.Instance.ProfileCardObjectTable.ContainsKey(request.ProfileCardObjectTableId))
        {
            lock (user)
            {
                bool changed = request.IsBookmarked
                    ? user.ProfileCardBookmarks.Add(request.ProfileCardObjectTableId)
                    : user.ProfileCardBookmarks.Remove(request.ProfileCardObjectTableId);
                if (changed)
                    JsonDb.Save();
            }
        }
        await WriteDataAsync(new Empty());
    }
}
