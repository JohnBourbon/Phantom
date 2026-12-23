using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Outpost.Recycle;

[GameRequest("/outpost/RecycleRoom/PersonalResearchLevelUp")]
public class PersonalResearchLevelUp : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqPersonalResearchRecycleLevelUp req = await ReadData<ReqPersonalResearchRecycleLevelUp>();
        ResPersonalResearchRecycleLevelUp response = new();
        User user = GetUser();
        const int researchId = ResearchProgression.GeneralResearchId;

        lock (user)
        {
            if (req.LevelUpCount <= 0 || !user.ResearchProgress.TryGetValue(researchId, out var progress) ||
                !GameData.Instance.RecycleResearchStats.TryGetValue(researchId, out var research))
            {
                ResearchProgression.Reject(ctx!, "General Research: invalid upgrade count or research has not started.");
                return;
            }

            if (ResearchProgression.CheckResearchAccess(user, research) is { } reason)
            {
                ResearchProgression.Reject(ctx!, reason);
                return;
            }

            DbItemData? updatedItem = null;
            for (int i = 0; i < req.LevelUpCount; i++)
            {
                var item = ResearchProgression.TryLevelUp(user, research, progress, out var failure, updatedItem);
                if (item == null)
                {
                    if (updatedItem == null)
                    {
                        ResearchProgression.Reject(ctx!, failure);
                        return;
                    }
                    Logging.WriteLine($"[recycling-room] {failure}", LogType.Info);
                    break;
                }
                updatedItem = item;
            }

            response.Recycle = new() { Tid = researchId, Lv = progress.Level };
            response.Item = NetUtils.UserItemDataToNet(updatedItem!);
            JsonDb.Save();
        }

        await WriteDataAsync(response);
    }
}
