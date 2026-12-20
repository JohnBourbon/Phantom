using Phantom.Server.Data;
using Phantom.Server.Models;
using Google.Protobuf.Collections;

namespace Phantom.Server.LobbyServer.Simroom;

internal static class SimRoomRun
{
    public const int FullHp = 10000;
    public const int LegacyBuffLimit = 8;

    public static SimRoomEvent? FindEvent(User user, NetSimRoomEventLocationInfo? location, int eventId)
    {
        var room = user.ResetableData.SimRoomData;
        if (!room.Entered || location is null || eventId <= 0)
            return null;

        return room.Events.FirstOrDefault(roomEvent => roomEvent.Location.Chapter == location.Chapter &&
            roomEvent.Location.Stage == location.Stage && roomEvent.Location.Order == location.Order &&
            (roomEvent.Battle.Id == eventId || roomEvent.Selection.Id == eventId));
    }

    public static bool CanStart(User user, SimRoomEvent roomEvent)
    {
        var events = user.ResetableData.SimRoomData.Events;
        int stage = roomEvent.Location.Stage;
        return !events.Any(other => other != roomEvent && other.Location.Stage == stage &&
                (other.Battle.Progress != 0 || other.Selection.Group.Any(HasStarted))) &&
            events.Where(other => other.Location.Stage < stage).GroupBy(other => other.Location.Stage)
                .All(group => group.Any(IsComplete));
    }

    public static bool IsComplete(SimRoomEvent roomEvent)
    {
        if (roomEvent.Battle.Progress == (int)SimRoomBattleEventProgress.RewardReceived)
            return true;

        // A displayed option can contain several effects with the same selection number.
        var selection = roomEvent.Selection;
        var effects = selection.Group.Where(effect => effect.SelectionNumber == selection.SelectedNumber);
        return effects.Any() && effects.All(IsEffectComplete);
    }

    // Older saves marked the effect done when the buff was rolled, before it was claimed.
    public static bool IsEffectComplete(SimRoomSelectionGroupElement effect) =>
        effect.IsDone && (effect.RandomBuff == 0 || effect.BuffClaimed);

    private static bool HasStarted(SimRoomSelectionGroupElement effect) =>
        effect.IsDone || effect.RandomBuff > 0;

    public static bool CanSelectOption(SimRoomEvent roomEvent, int number)
    {
        var effects = roomEvent.Selection.Group;
        return effects.Any(effect => effect.SelectionNumber == number) &&
            !effects.Any(effect => HasStarted(effect) && effect.SelectionNumber != number);
    }

    public static void Select(User user, SimRoomEvent roomEvent)
    {
        foreach (var other in user.ResetableData.SimRoomData.Events)
        {
            if (other == roomEvent || other.Location.Stage != roomEvent.Location.Stage || IsComplete(other))
                continue;
            other.Selected = false;
            other.Battle.PendingTeam = 0;
            other.Battle.PendingRoster = [];
        }
        roomEvent.Selected = true;
    }

    public static long[]? GetRoster(User user, int teamNumber)
    {
        if (teamNumber <= 0 || SimRoomHelper.GetTeamData(user, teamNumber, null) is not { } team)
            return null;
        var roster = team.Slots.Where(slot => slot.Value > 0).OrderBy(slot => slot.Slot).Select(slot => slot.Value).ToArray();
        return roster.Length is >= 1 and <= 5 && roster.Distinct().Count() == roster.Length &&
            roster.All(csn => user.GetCharacterBySerialNumber(csn) is not null) ? roster : null;
    }

    public static void AddTeam(User user, int number, RepeatedField<NetTeamData> teams)
    {
        if (SimRoomHelper.GetTeamData(user, number, null) is { } team)
            teams.Add(team.Clone());
    }

    public static SimRoomSelectionGroupElement? FindChoice(User user, NetSimRoomEventLocationInfo? location,
        int eventId, int number, int elementId, out SimRoomEvent? roomEvent)
    {
        roomEvent = FindEvent(user, location, eventId);
        if (roomEvent is null || roomEvent.Selection.Id != eventId || !CanStart(user, roomEvent) ||
            !CanSelectOption(roomEvent, number))
            return null;
        return roomEvent.Selection.Group.FirstOrDefault(choice => choice.Id == elementId && choice.SelectionNumber == number);
    }

    public static void SelectOption(User user, SimRoomEvent roomEvent, int number)
    {
        Select(user, roomEvent);
        roomEvent.Selection.SelectedNumber = number;
    }

    public static void CompleteChoice(User user, SimRoomEvent roomEvent, SimRoomSelectionGroupElement choice)
    {
        SelectOption(user, roomEvent, choice.SelectionNumber);
        choice.IsDone = true;
    }

    public static IEnumerable<int> ActiveBuffs(SimRoomData room) =>
        room.Buffs.Union(room.LegacyBuffs.Except(room.RemovedLegacyBuffs));

    public static void RemoveActiveBuff(SimRoomData room, int buff)
    {
        room.Buffs.Remove(buff);
        if (room.LegacyBuffs.Contains(buff))
            room.RemovedLegacyBuffs.Add(buff);
    }

    public static bool TryApplyBuffReward(SimRoomData room, int buffToAdd, int buffToDelete)
    {
        if (buffToDelete > 0 && !ActiveBuffs(room).Contains(buffToDelete))
            return false;

        if (buffToDelete > 0 && buffToDelete != buffToAdd)
            RemoveActiveBuff(room, buffToDelete);
        if (buffToAdd > 0 && !ActiveBuffs(room).Contains(buffToAdd))
            room.Buffs.Add(buffToAdd);
        return true;
    }

    public static bool TryClaimBuffOffer(User user, SimRoomEvent roomEvent,
        SimRoomSelectionGroupElement effect, int buffToDelete)
    {
        if (effect.BuffClaimed)
            return true;

        var room = user.ResetableData.SimRoomData;
        int buff = effect.RandomBuff;
        if (buff <= 0 || !TryApplyBuffReward(room, buff, buffToDelete))
            return false;

        if (buffToDelete > 0 && buffToDelete != buff)
            effect.DeletedBuffs.Add(buffToDelete);

        effect.AcquiredBuffs.Add(buff);
        effect.BuffClaimed = true;
        CompleteChoice(user, roomEvent, effect);
        return true;
    }

    public static SimulationRoomChapterRecord? SimpleChapter()
    {
        return GameData.Instance.SimulationRoomChapterTable.Values.Where(chapter => chapter.SimpleSimulationActive)
            .OrderByDescending(chapter => chapter.DifficultyId).ThenByDescending(chapter => chapter.Chapter)
            .FirstOrDefault();
    }

    public static NetSimRoomSimpleModeBuffSelectionInfo? SimpleSelection(User user)
    {
        var room = user.ResetableData.SimRoomData;
        if (!room.SimpleBuffSelectionPending)
            return null;
        var selection = new NetSimRoomSimpleModeBuffSelectionInfo
        {
            RemainingBuffSelectCount = Math.Max(0, LegacyBuffLimit - room.LegacyBuffs.Count)
        };
        selection.BuffOptions.AddRange(room.Buffs.Except(room.LegacyBuffs));
        return selection;
    }
}
