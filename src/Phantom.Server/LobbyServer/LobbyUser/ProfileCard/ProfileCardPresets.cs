using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Protos.ProfileCard;

namespace Phantom.Server.LobbyServer.LobbyUser.ProfileCard;

internal static class ProfileCardPresets
{
    private const int PresetCount = 5;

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
        NormalizeSlots(user);
        var response = new ProfileCardPresetList { RepresentativeSlot = user.RepresentativeProfileCardSlot };
        for (int slot = 1; slot <= PresetCount; slot++)
            response.Presets.Add(new ProfileCardPreset
            {
                Slot = slot,
                Layout = user.ProfileCardPresets.TryGetValue(slot, out var bytes)
                    ? ByteString.CopyFrom(bytes)
                    : DefaultLayout().ToByteString()
            });
        return response;
    }

    internal static bool Save(User user, int slot, ByteString bytes)
    {
        if (slot is < 0 or > PresetCount || bytes.IsEmpty)
            return false;

        var layout = ProfileCardDecorationLayout.Parser.ParseFrom(bytes);
        NormalizeSlots(user);
        if (slot == 0)
            slot = user.RepresentativeProfileCardSlot;
        user.ProfileCardPresets[slot] = bytes.ToByteArray();
        if (slot == user.RepresentativeProfileCardSlot)
            user.ProfileCardDecoration = layout;
        return true;
    }

    internal static bool Select(User user, int slot)
    {
        if (slot is < 1 or > PresetCount)
            return false;

        NormalizeSlots(user);
        if (!user.ProfileCardPresets.TryGetValue(slot, out var bytes))
            user.ProfileCardPresets.Add(slot, bytes = DefaultLayout().ToByteArray());

        var layout = ProfileCardDecorationLayout.Parser.ParseFrom(bytes);
        user.RepresentativeProfileCardSlot = slot;
        user.ProfileCardDecoration = layout;
        return true;
    }

    // Older Phantom builds exposed the original card as slot 0.
    // Call while holding the user lock, before listing or changing the numbered slots.
    private static void NormalizeSlots(User user)
    {
        int main = user.RepresentativeProfileCardSlot;
        bool legacyMain = main is < 1 or > PresetCount;
        var presets = user.ProfileCardPresets;
        if (!legacyMain && presets.ContainsKey(main) && !presets.ContainsKey(0))
            return;

        int free = Enumerable.Range(1, PresetCount).FirstOrDefault(slot => !presets.ContainsKey(slot));
        if (legacyMain || !presets.ContainsKey(main))
        {
            byte[] original = presets.GetValueOrDefault(main) ?? GetRepresentative(user).ToByteArray();
            int destination = legacyMain ? (free == 0 ? 1 : free) : main;
            if (main != destination && presets.TryGetValue(destination, out var displaced))
                presets[main] = displaced;
            else if (main == 0)
                presets.Remove(0);
            presets[destination] = original;
            user.RepresentativeProfileCardSlot = destination;
        }
        else if (free > 0 && presets.Remove(0, out var legacy))
        {
            presets.Add(free, legacy);
        }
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
        // The client treats the presence of this timestamp as a ban, even when it is in the past.
        await WriteDataAsync(new ProfileCardEditingStatus());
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
        await WriteDataAsync(new ProfileCardEditingStatus());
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

        await WriteDataAsync(new ProfileCardEditingStatus());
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
