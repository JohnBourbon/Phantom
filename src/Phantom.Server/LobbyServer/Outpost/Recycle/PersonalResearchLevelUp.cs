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
            if (user.ResearchProgress.TryGetValue(researchId, out var progress) &&
                GameData.Instance.RecycleResearchStats.TryGetValue(researchId, out var research))
            {
                DbItemData? updatedItem = null;
                for (int i = 0; i < req.LevelUpCount; i++)
                {
                    var item = ResearchProgression.TryLevelUp(user, research, progress, updatedItem);
                    if (item == null)
                        break;
                    updatedItem = item;
                }

                response.Recycle = new() { Tid = researchId, Lv = progress.Level };
                if (updatedItem != null)
                {
                    response.Item = NetUtils.UserItemDataToNet(updatedItem);
                    JsonDb.Save();
                }
            }
        }

        await WriteDataAsync(response);
    }
}
