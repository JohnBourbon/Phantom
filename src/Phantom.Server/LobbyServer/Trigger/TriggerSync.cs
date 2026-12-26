using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.LobbyServer.Character;
using Phantom.Server.LobbyServer.Event.Mission;
using Phantom.Server.LobbyServer.Mission;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.TriggerController;

[GameRequest("/trigger/sync")]
public class TriggerSync : LobbyMessage
{
    private const int CurrentTriggerHistoryVersion = 6;
    // Store mission workarounds separately from Alice Diary and real Arena activity.
    private const int RookieArenaDailyMissionId = 10018;
    private const int RookieArenaWeeklyMissionId = 20016;
    private const Trigger RookieArenaDailyCredit = (Trigger)(-RookieArenaDailyMissionId);
    private const Trigger RookieArenaWeeklyCredit = (Trigger)(-RookieArenaWeeklyMissionId);

    protected override async Task HandleAsync()
    {
        ReqSyncTrigger req = await ReadData<ReqSyncTrigger>();
        User user = GetUser();
        JsonDb.SyncDailyMissionActivity(user, includePassProgress: true);
        LevelUp.ReportHighestLevel(user, GameContext);
        AliceDiaryProgress.Sync(user, GameContext);
        ObtainDailyMissionReward.SyncDayByDaySocialPoints(user, GameContext);
        SyncRookieArenaMissions(user);
        ChallengeProgress.Sync(user, GameContext);

        // This request is responsible for fetching a log for
        // daily, weekly, challenge mission completion.
        // This endpoint also returns the entire "history" for the account when 
        // Seq = 0, which the client does when it is started for the first time, or when 
        // the "Clear Cache" option is invoked. 
        // When Seq = 0, the server limits the responses to 2000 items,
        // and HasRemainData is set to true.
        // TODO: Is it necessary to store the entire account history each time a stage
        // is cleared, why does the official server do this?

        ResSyncTrigger response = new();
        Logging.WriteLine($"[TriggerSync] User {user.ID} requested trigger sync from seq {req.Seq}", LogType.Debug);

        long maxId = GameContext.Triggers
            .Where(x => x.UserId == user.ID)
            .Select(x => (long?)x.Id)
            .Max() ?? 0;

        long effectiveSeq = req.Seq;
        bool needsHistorySync = user.TriggerHistoryVersion < CurrentTriggerHistoryVersion;
        if (effectiveSeq > maxId || (needsHistorySync && effectiveSeq > 0))
        {
            Logging.WriteLine($"[TriggerSync] Restarting from seq 0 for user {user.ID} (client seq {req.Seq}, max seq {maxId}, history update: {needsHistorySync})", LogType.Info);
            response.Restart = true;
            effectiveSeq = 0;
        }

        // Look for triggers past that amount in ascending ID order
        TriggerModelNew[] newTriggers = [.. GameContext.Triggers
            .Where(x => x.Id > effectiveSeq && x.UserId == user.ID)
            .OrderBy(x => x.Id)];

        // Return triggers (paged up to 2000)
        int triggerCount = 0;
        foreach (TriggerModelNew item in newTriggers)
        {
            var trigger = item.ToNet();
            if (item.Type == AliceDiaryProgress.RookieArenaDiaryCredit)
            {
                if (!AliceDiaryProgress.AutoCompleteRookieArenaMissions)
                    continue;

                // The client uses the shared Arena counter to render diary progress.
                trigger.Trigger = (int)Trigger.RookieArenaPlayCount;
            }
            else if (item.Type is RookieArenaDailyCredit or RookieArenaWeeklyCredit)
            {
                trigger.Trigger = (int)Trigger.RookieArenaPlayCount;
            }
            else if (item.Type == ChallengeProgress.RookieChallengeCredit)
            {
                trigger.Trigger = (int)Trigger.WinArena;
            }
            else if (item.Type == ChallengeProgress.SocialChallengeCredit)
            {
                trigger.Trigger = (int)Trigger.SendFriendShipPoint;
                // Challenge credit is lifetime progress, outside the daily and weekly windows.
                var creditedAt = new DateTime(trigger.CreatedAt, DateTimeKind.Utc);
                trigger.CreatedAt = Math.Min(JsonDb.GetDailyMissionStart(creditedAt).Ticks,
                    User.GetWeeklyMissionResetTime(creditedAt).Ticks) - 1;
            }
            else if (item.Type == TriggerModelNew.RecordedRecruitment)
            {
                trigger.Trigger = (int)Trigger.GachaCharacter;
            }
            else if (item.Type is TriggerModelNew.MissionPassSocialPointCredit or TriggerModelNew.DayByDaySocialPointCredit)
            {
                trigger.Trigger = (int)Trigger.SendFriendShipPoint;
            }
            else if (item.Type == Trigger.GachaCharacter && item.Value > 0 && trigger.CreatedAt > 0)
            {
                // Lifetime totals have no pull dates. Keep them outside the week
                // in which they were imported so they never count as new pulls.
                var importedAt = new DateTime(trigger.CreatedAt, DateTimeKind.Utc);
                trigger.CreatedAt = User.GetWeeklyMissionResetTime(importedAt).Ticks - 1;
            }

            triggerCount++;
            response.Triggers.Add(trigger);

            if (triggerCount >= 2000)
            {
                response.HasRemainData = true;
                break;
            }
        }
        await WriteDataAsync(response);

        if (needsHistorySync)
        {
            lock (user)
            {
                if (user.TriggerHistoryVersion < CurrentTriggerHistoryVersion)
                {
                    user.TriggerHistoryVersion = CurrentTriggerHistoryVersion;
                    JsonDb.Save();
                }
            }
        }
    }

    private void SyncRookieArenaMissions(User user)
    {
        DateTime now = DateTime.UtcNow;
        int resetHour = JsonDb.Instance.ResetHourUtcTime;
        DateTime dayStart = now.AddHours(-resetHour).Date.AddHours(resetHour);

        lock (user)
        {
            FillRookieArenaMission(user, RookieArenaDailyMissionId, HandlerType.MissionDaily,
                RookieArenaDailyCredit, dayStart);
            FillRookieArenaMission(user, RookieArenaWeeklyMissionId, HandlerType.MissionWeekly,
                RookieArenaWeeklyCredit, User.GetWeeklyMissionResetTime(now));
        }
    }

    private void FillRookieArenaMission(User user, int missionId, HandlerType period, Trigger credit, DateTime start)
    {
        if (!GameData.Instance.TriggerTable.TryGetValue(missionId, out var mission) ||
            mission.HandlerType != period || mission.Trigger != Trigger.RookieArenaPlayCount ||
            mission.ConditionValue <= 0)
            return;

        long startTicks = TriggerModelNew.GetStoredTimestamp(start);
        var progress = GameContext.Triggers.Where(trigger =>
            trigger.UserId == user.ID && trigger.CreatedAt >= startTicks &&
            trigger.ConditionId == mission.ConditionId);

        // The weekly counter already includes the daily credits in the same week.
        long count = progress.Where(trigger => trigger.Type == Trigger.RookieArenaPlayCount ||
            trigger.Type == RookieArenaDailyCredit ||
            (period == HandlerType.MissionWeekly && trigger.Type == RookieArenaWeeklyCredit))
            .Sum(trigger => (long)trigger.Value);
        if (count < mission.ConditionValue)
            user.AddTrigger(credit, (int)(mission.ConditionValue - count), mission.ConditionId);
    }
}

