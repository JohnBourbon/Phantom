using Google.Protobuf.WellKnownTypes;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Minigame.TTS;

[GameRequest("/MiniGame/TTS/AlbumRedDotCutoffDate/Update")]
public sealed class UpdateAlbumRedDotCutoffDate : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqUpdateTtsAlbumRedDotCutoffDate>();
        var user = GetUser();
        if (request.Timestamp is { Seconds: > 0, Nanos: >= 0 and < 1_000_000_000 } viewedAt)
        {
            var now = Timestamp.FromDateTime(DateTime.UtcNow);
            var cutoff = viewedAt.CompareTo(now) <= 0 ? viewedAt : now;
            lock (user)
            {
                bool changed = false;
                // The request has no manager ID. All T.T.S. managers use the same album shop.
                foreach (var state in user.TTSGameData.Values)
                {
                    if (state.DateFromShop != null && cutoff.CompareTo(state.DateFromShop) <= 0)
                        continue;
                    state.DateFromShop = cutoff.Clone();
                    changed = true;
                }
                if (changed) JsonDb.Save();
            }
        }

        await WriteDataAsync(new ResUpdateTtsAlbumRedDotCutoffDate());
    }
}
