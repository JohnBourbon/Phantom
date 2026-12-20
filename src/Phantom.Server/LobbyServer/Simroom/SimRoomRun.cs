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
                (other.Battle.Progress != 0 || other.Selection.Group.Any(choice => choice.IsDone))) &&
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
        return effects.Any() && effects.All(effect => effect.IsDone);
    }

    public static bool CanSelectOption(SimRoomEvent roomEvent, int number)
    {
        var effects = roomEvent.Selection.Group;
        return effects.Any(effect => effect.SelectionNumber == number) &&
            !effects.Any(effect => effect.IsDone && effect.SelectionNumber != number);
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

    public static void CompleteChoice(User user, SimRoomEvent roomEvent, SimRoomSelectionGroupElement choice)
    {
        Select(user, roomEvent);
        roomEvent.Selection.SelectedNumber = choice.SelectionNumber;
        choice.IsDone = true;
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
