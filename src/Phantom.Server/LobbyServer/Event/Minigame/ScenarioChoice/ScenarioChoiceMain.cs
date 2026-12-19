using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;
using Google.Protobuf.Collections;

namespace Phantom.Server.LobbyServer.Event.Minigame.ScenarioChoice;

public static class ScenarioChoiceMain
{
    internal static MiniGameStoryChoice State(User user, int id)
    {
        if (!GameData.Instance.ScenarioChoiceManagerTable.ContainsKey(id))
            throw new InvalidOperationException("Unknown Scenario Choice game.");
        if (!user.MiniGameStoryChoice.TryGetValue(id, out var state))
            user.MiniGameStoryChoice[id] = state = new MiniGameStoryChoice { Id = id };
        var manager = GameData.Instance.ScenarioChoiceManagerTable[id];
        var scenes = GameData.Instance.ScenarioChoiceFlowTable.Values
            .Where(x => x.GroupId == manager.FlowGroupId).Select(x => x.ScenarioGroupId).ToHashSet();
        state.SeenChoices = state.SeenChoices.Select(scene =>
            GameData.Instance.EventScenarioDialogTable.TryGetValue(scene, out var dialog)
                ? dialog.GroupId ?? scene : scene).Where(scene => scenes.Contains(scene)).Distinct().ToList();
        return state;
    }

    public static ScenarioChoiceData GetData(User user, int id)
    {
        lock (user)
        {
            var state = State(user, id);
            var response = new ScenarioChoiceData
            { LastSeenEventScenarioDialogTableGroupId = state.LastSeen ?? "" };
            response.ChosenChoices.AddRange(state.Choices);
            response.ViewedScenarioSceneList.AddRange(state.SeenChoices);
            response.ReceivedScenarioChoiceProgressRewardTableIdList.AddRange(state.ClaimedProgress);
            response.OwnedScenarioChoiceItemDataList.AddRange(state.Items.Select(x =>
                new ScenarioChoiceData.Types.ScenarioChoiceItemData { ItemTableId = x.Key, IsUnchecked = x.Value }));
            response.OwnedScenarioChoiceAlbumDataList.AddRange(state.Albums.Select(x =>
                new ScenarioChoiceData.Types.ScenarioChoiceAlbumData
                { AlbumTableId = x.Key, IsUnchecked = x.Value, HasReward = !state.ClaimedAlbums.Contains(x.Key) &&
                    GameData.Instance.ScenarioChoiceAlbumTable.GetValueOrDefault(x.Key)?.RewardId > 0 }));
            JsonDb.Save();
            return response;
        }
    }

    public static ScenarioChoiceData Update(User user, int id, string scene, RepeatedField<string> choices)
    {
        lock (user)
        {
            var state = State(user, id);
            var data = GameData.Instance;
            var manager = data.ScenarioChoiceManagerTable[id];
            if (!data.ScenarioChoiceFlowTable.Values.Any(x => x.GroupId == manager.FlowGroupId && x.ScenarioGroupId == scene))
                return GetData(user, id);
            var required = data.ScenarioChoiceItemRequireTable.Values.Where(x => x.GroupId == manager.ChoiceItemGroupId &&
                x.ScenarioGroupId == scene && choices.Contains(x.ChoiceConditionId ?? "")).ToList();
            if (required.Any(x => x.RequireItemIdList.Any(item => !state.Items.ContainsKey(item))))
                return GetData(user, id);
            var dialogs = data.EventScenarioDialogTable.Values.Where(x => x.GroupId == scene).ToList();
            foreach (string choice in choices.Where(choice => dialogs.Any(x => x.Id == choice)))
                if (!state.Choices.Contains(choice)) state.Choices.Add(choice);
            if (!state.SeenChoices.Contains(scene)) state.SeenChoices.Add(scene);
            state.LastSeen = scene;
            state.HasEntered = true;
            foreach (var item in data.ScenarioChoiceItemUnlockTable.Values.Where(x =>
                x.GroupId == manager.ChoiceItemGroupId && x.ScenarioGroupId == scene &&
                state.Choices.Contains(x.ChoiceConditionId ?? "")))
                state.Items.TryAdd(item.UnlockItemId, true);
            foreach (var album in data.ScenarioChoiceAlbumTable.Values.Where(x => x.GroupId == manager.AlbumGroupId &&
                dialogs.Any(dialog => string.Equals(dialog.SetImage, x.ResourceId, StringComparison.OrdinalIgnoreCase))))
                state.Albums.TryAdd(album.Id, true);
            JsonDb.Save();
            return GetData(user, id);
        }
    }

    internal static bool HasProgressReward(User user, int id, int rewardId)
    {
        var state = State(user, id);
        var data = GameData.Instance;
        var manager = data.ScenarioChoiceManagerTable[id];
        var reward = data.ScenarioChoiceProgressRewardTable.GetValueOrDefault(rewardId);
        int total = data.ScenarioChoiceFlowTable.Values.Count(x => x.GroupId == manager.FlowGroupId);
        return reward != null && reward.GroupId == manager.ChoiceProgressGroupId &&
            !state.ClaimedProgress.Contains(rewardId) && total > 0 &&
            state.SeenChoices.Count * 100 >= reward.ProgressRatio * total;
    }

    internal static NetRewardData Claim(User user, int id, IEnumerable<int> ids, bool album)
    {
        var state = State(user, id);
        var data = GameData.Instance;
        var reward = new NetRewardData();
        foreach (int requested in ids.Distinct())
        {
            int rewardId;
            if (album)
            {
                if (!state.Albums.ContainsKey(requested) || state.ClaimedAlbums.Contains(requested)) continue;
                rewardId = data.ScenarioChoiceAlbumTable.GetValueOrDefault(requested)?.RewardId ?? 0;
            }
            else
            {
                if (!HasProgressReward(user, id, requested)) continue;
                rewardId = data.ScenarioChoiceProgressRewardTable[requested].RewardId;
            }
            if (rewardId > 0 && data.GetRewardTableEntry(rewardId) == null) continue;
            if (rewardId > 0) reward.MergeFrom(RewardUtils.RegisterRewardsForUser(user, rewardId));
            (album ? state.ClaimedAlbums : state.ClaimedProgress).Add(requested);
        }
        return reward;
    }
}
