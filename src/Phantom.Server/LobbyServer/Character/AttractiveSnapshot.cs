using Phantom.Server.Data;

namespace Phantom.Server.LobbyServer.Character;

internal static class AttractiveSnapshot
{
    internal static NetUserAttractiveData Create(User user, NetUserAttractiveData bond)
    {
        var snapshot = bond.Clone();
        snapshot.CanCounselToday = user.CanCounselToday(bond.NameCode);

        // The save tracks reward row IDs. The Advice Diary restores checked episodes by bond level.
        var levels = GameData.Instance.AttractiveLevelReward.Values
            .Where(reward => reward.NameCode == bond.NameCode &&
                (bond.ObtainedRewardLevels.Contains(reward.Id) ||
                 (!string.IsNullOrEmpty(reward.AttractiveScenarioGroupId) &&
                  user.CompletedScenarios.Contains(reward.AttractiveScenarioGroupId))))
            .Select(reward => reward.AttractiveLevel)
            .Distinct()
            .Order();

        snapshot.ObtainedRewardLevels.Clear();
        snapshot.ObtainedRewardLevels.AddRange(levels);
        return snapshot;
    }
}
