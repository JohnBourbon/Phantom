using Phantom.Server.Data;
using Phantom.Server.Models;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Intercept;

internal static class InterceptionHistory
{
    public static InterceptionHistorySlot[] CaptureTeam(User user, int type, int teamNumber)
    {
        var teamType = type == 2 ? TeamType.InterceptSpecial : TeamType.InterceptNormal;
        var team = user.UserTeams.GetValueOrDefault((int)teamType)?.Teams
            .FirstOrDefault(team => team.TeamNumber == teamNumber);
        return team is null ? [] : CaptureSlots(user, team.Slots.Select(slot => (slot.Slot, slot.Value)));
    }

    public static InterceptionClearHistory[] Append(User user, PendingInterceptionBattle battle,
        ReqClearIntercept request)
    {
        var slots = battle.Slots;
        if (slots.Length == 0 && request.AntiCheatBattleData is { } battleData)
            slots = CaptureSlots(user, battleData.Characters.Select(character => (character.Slot, character.Csn)));

        int step = InterceptionMissionProgress.GetRewardStep((InterceptType)battle.Type, battle.BossId, request.Damage);

        return [.. user.InterceptionHistory, new InterceptionClearHistory(
            battle.Type, battle.BossId, request.Damage, step, DateTime.UtcNow.Ticks, slots)];
    }

    private static InterceptionHistorySlot[] CaptureSlots(User user, IEnumerable<(int Slot, long Csn)> team)
    {
        var slots = new List<InterceptionHistorySlot>();
        foreach (var (slot, csn) in team.Where(entry => entry.Slot is >= 1 and <= 5 && entry.Csn > 0)
                     .DistinctBy(entry => entry.Slot).OrderBy(entry => entry.Slot))
        {
            if (user.GetCharacterBySerialNumber(csn) is not { } character)
                continue;

            int level = user.GetCharacterLevel(character.Csn, character.Level);
            slots.Add(new InterceptionHistorySlot(slot, character.Tid, level, FormulaUtils.CalculateCP(user, csn)));
        }
        return [.. slots];
    }
}
