using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Outpost.Recycle;

[GameRequest("/outpost/RecycleRoom/RunResearch")]
public class RunResearch : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqRecycleRunResearch req = await ReadData<ReqRecycleRunResearch>();
        User user = GetUser();
        ResRecycleRunResearch response = new();

        lock (user)
        {
            if (!user.ResearchProgress.TryGetValue(req.Tid, out var progress) &&
                GameData.Instance.RecycleResearchStats.TryGetValue(req.Tid, out var research) &&
                ResearchProgression.CanUnlock(user, research))
            {
                progress = new();
                ResearchProgression.UpdateStats(research, progress);
                user.ResearchProgress.Add(req.Tid, progress);
                JsonDb.Save();
            }

            if (progress != null)
                response.Recycle = new() { Tid = req.Tid, Lv = progress.Level };
        }

        await WriteDataAsync(response);
    }
}
