using Phantom.Server.Data;

namespace Phantom.Server.LobbyServer.Team;

internal static class SupportCharacterUsage
{
    private const int SupportSlotValueType = 1;

    private static DailySupportUsage Today(User user)
    {
        int day = User.GetDailyMissionDay(DateTime.UtcNow).DayNumber;
        if (user.SupportUsage.DayNumber != day)
            user.SupportUsage = new() { DayNumber = day };
        return user.SupportUsage;
    }

    private static IEnumerable<int> SupportIds(SupportContentsRecord content) =>
        GameData.Instance.SupportCharacterGroupTable.Values
            .Where(entry => entry.GroupId == content.GroupId)
            .Select(entry => entry.SupportCharacterId)
            .Distinct();

    internal static ResListSupportCharacterUsedCount List(User user, IEnumerable<int> teamTypes)
    {
        var response = new ResListSupportCharacterUsedCount();
        var today = Today(user);
        var requested = teamTypes.ToHashSet();
        foreach (var content in GameData.Instance.SupportContentsTable.Values)
        {
            int teamType = (int)content.ContentsType;
            if (!requested.Contains(teamType))
                continue;

            var used = today.UsedByTeamType.GetValueOrDefault(teamType);
            foreach (int id in SupportIds(content))
            {
                response.SupportCharacterUsedCountList.Add(new NetSupportCharacterUsedCount
                {
                    TeamType = teamType,
                    SupportCharacterId = id,
                    UsedSupportCharacterCount = content.UseValue > 0
                        ? Math.Clamp(used?.GetValueOrDefault(id) ?? 0, 0, content.UseValue) : 0
                });
            }
        }
        return response;
    }

    // Called under the user lock after validating the battle, before saving the entry.
    internal static bool TryConsume(User user, TeamType teamType, int stageId, int teamNumber,
        long clientTime, out bool consumed)
    {
        consumed = false;
        var team = user.UserTeams.GetValueOrDefault((int)teamType)?.Teams
            .FirstOrDefault(entry => entry.TeamNumber == teamNumber);
        var supportSlots = team?.Slots.Where(slot => slot.ValueType == SupportSlotValueType)
            .Select(slot => slot.Value).Distinct().ToArray() ?? [];
        if (supportSlots.Length == 0)
            return true;

        var content = GameData.Instance.SupportContentsTable.Values
            .FirstOrDefault(record => record.ContentsType == teamType);
        if (content is null)
            return false;

        var allowedIds = SupportIds(content).ToHashSet();
        if (supportSlots.Any(id => id <= 0 || id > int.MaxValue || !allowedIds.Contains((int)id)))
            return false;
        if (content.UseValue <= 0)
            return true;

        var today = Today(user);
        var receipt = new SupportBattleEntry((int)teamType, stageId, teamNumber, clientTime);
        if (clientTime > 0 && today.ChargedEntries.Contains(receipt))
            return true;

        var used = today.UsedByTeamType.GetValueOrDefault((int)teamType) ?? [];
        if (supportSlots.Any(id => used.GetValueOrDefault((int)id) >= content.UseValue))
            return false;

        foreach (long id in supportSlots)
            used[(int)id] = used.GetValueOrDefault((int)id) + 1;
        today.UsedByTeamType[(int)teamType] = used;
        if (clientTime > 0)
            today.ChargedEntries.Add(receipt);
        consumed = true;
        return true;
    }
}
