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
            if (!GameData.Instance.RecycleResearchStats.TryGetValue(req.Tid, out var research))
            {
                ResearchProgression.Reject(ctx!, $"Unknown research {req.Tid}.");
                return;
            }

            if (ResearchProgression.CheckResearchAccess(user, research) is { } reason)
            {
                ResearchProgression.Reject(ctx!, reason);
                return;
            }

            if (!user.ResearchProgress.TryGetValue(req.Tid, out var progress))
            {
                if (!ResearchProgression.PayUnlockCost(user, research))
                {
                    ResearchProgression.Reject(ctx!, $"Research {req.Tid}: unlock cost cannot be paid.");
                    return;
                }
                progress = new();
                ResearchProgression.UpdateStats(research, progress);
                user.ResearchProgress.Add(req.Tid, progress);
                JsonDb.Save();
            }

            response.Recycle = new() { Tid = req.Tid, Lv = progress.Level };
        }

        await WriteDataAsync(response);
    }
}
