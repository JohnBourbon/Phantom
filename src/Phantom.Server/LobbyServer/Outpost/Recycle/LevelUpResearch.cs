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
            if (user.ResearchProgress.TryGetValue(req.Tid, out var progress) &&
                GameData.Instance.RecycleResearchStats.TryGetValue(req.Tid, out var research))
            {
                var updatedItems = new Dictionary<long, DbItemData>();
                int count = research.RecycleType == RecycleType.Personal ? 1 : req.LevelUpCount;
                for (int i = 0; i < count; i++)
                {
                    var item = ResearchProgression.TryLevelUp(user, research, progress);
                    if (item == null)
                        break;
                    updatedItems[item.Isn] = item;
                }

                response.Recycle = new() { Tid = req.Tid, Lv = progress.Level };
                response.Items.AddRange(updatedItems.Values.Select(item => NetUtils.UserItemDataToNet(item)));
                if (updatedItems.Count > 0)
                    JsonDb.Save();
            }
        }

        await WriteDataAsync(response);
    }
}
