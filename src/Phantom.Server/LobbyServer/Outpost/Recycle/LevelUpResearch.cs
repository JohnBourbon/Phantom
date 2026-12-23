using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Outpost.Recycle;

[GameRequest("/outpost/RecycleRoom/LevelUpResearch")]
public class LevelUpResearch : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqRecycleLevelUpResearch req = await ReadData<ReqRecycleLevelUpResearch>();
        User user = GetUser();
        ResRecycleLevelUpResearch response = new();

        lock (user)
        {
            if (req.LevelUpCount <= 0 || !user.ResearchProgress.TryGetValue(req.Tid, out var progress) ||
                !GameData.Instance.RecycleResearchStats.TryGetValue(req.Tid, out var research))
            {
                ResearchProgression.Reject(ctx!, $"Research {req.Tid}: invalid upgrade count or research has not started.");
                return;
            }

            if (ResearchProgression.CheckResearchAccess(user, research) is { } reason)
            {
                ResearchProgression.Reject(ctx!, reason);
                return;
            }

            var updatedItems = new Dictionary<long, DbItemData>();
            int count = research.RecycleType == RecycleType.Personal ? 1 : req.LevelUpCount;
            for (int i = 0; i < count; i++)
            {
                var item = ResearchProgression.TryLevelUp(user, research, progress, out var failure,
                    updatedItems: updatedItems);
                if (item == null)
                {
                    if (i == 0)
                    {
                        ResearchProgression.Reject(ctx!, failure);
                        return;
                    }
                    Logging.WriteLine($"[recycling-room] {failure}", LogType.Info);
                    break;
                }
                updatedItems[item.Isn] = item;
            }

            response.Recycle = new() { Tid = req.Tid, Lv = progress.Level };
            response.Items.AddRange(updatedItems.Values.Select(NetUtils.UserItemDataToNet));
            JsonDb.Save();
        }

        await WriteDataAsync(response);
    }
}
