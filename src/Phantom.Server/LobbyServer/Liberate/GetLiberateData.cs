using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Liberate;

[GameRequest("/liberate/get")]
public class GetLiberateData : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetLiberateData>();
        var user = GetUser();
        ResGetLiberateData response = new();

        lock (user)
        {
            response.OpenLiberateTypeIdList.AddRange(GameData.Instance.LiberateTypeTable.Values
                .Where(type => LiberateHelper.IsTypeOpen(user, type)).Select(type => type.Id));
            if (user.LiberateDatas.TryGetValue(user.CurCharacterIdId, out var progress))
            {
                bool refreshed = LiberateHelper.Refresh(progress, DateTime.UtcNow);
                bool completed = LiberateHelper.CompleteSocialPointMissions(progress);
                if (refreshed || completed)
                    JsonDb.Save();

                response.LiberateData = progress.Clone();
            }
        }

        await WriteDataAsync(response);
    }
}
