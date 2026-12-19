using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Services;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Ranking;

internal sealed class ServerRankings
{
    private readonly record struct Entry(User Player, int Score);
    private readonly Dictionary<(RankingType Type, int Hall), List<Entry>> boards = [];
    private readonly Dictionary<ulong, string> nicknames;
    private readonly Dictionary<ulong, string> guildNames;

    public ServerRankings(GameContext context)
    {
        nicknames = context.Users.ToDictionary(account => account.ID, account => account.Nickname ?? "");
        guildNames = GuildService.MemberNames();
        var data = GameData.Instance;
        var upgradePoints = data.RankingPointTable.Values.ToLookup(point => (point.OriginalRare, point.Grade, point.Core));

        foreach (var player in JsonDb.Instance.Users.ToArray())
        {
            if (!nicknames.ContainsKey(player.ID))
                continue;

            lock (player)
            {
                if (data.StageDataRecords.TryGetValue(player.LastHardStageCleared, out var stage) &&
                    stage.ChapterMod == ChapterMod.Hard)
                    Add(RankingType.HardCampaign, player, stage.Id);

                Add(RankingType.TowerTribe, player, player.TowerProgress.GetValueOrDefault(CorporationTowerType.ALL));
                Add(RankingType.TowerElysion, player, player.TowerProgress.GetValueOrDefault(CorporationTowerType.ELYSION));
                Add(RankingType.TowerMissilis, player, player.TowerProgress.GetValueOrDefault(CorporationTowerType.MISSILIS));
                Add(RankingType.TowerTetra, player, player.TowerProgress.GetValueOrDefault(CorporationTowerType.TETRA));
                Add(RankingType.TowerOverspec, player, player.TowerProgress.GetValueOrDefault(CorporationTowerType.OVERSPEC));

                var upgrades = player.Characters
                    .Select(character => data.CharacterTable.GetValueOrDefault(character.Tid))
                    .OfType<CharacterRecord>()
                    .Where(character => data.GradeCoreTable.ContainsKey(character.GradeCoreId))
                    .Select(character =>
                    {
                        var grade = data.GradeCoreTable[character.GradeCoreId];
                        var points = upgradePoints[(character.OriginalRare, grade.Grade, grade.Core)]
                            .FirstOrDefault()?.Point ?? 0;
                        return (Character: character, Points: points);
                    })
                    .GroupBy(entry => (entry.Character.Corporation, entry.Character.NameCode))
                    .Select(group => (Corporation: group.Key.Corporation, Points: group.Max(entry => entry.Points)))
                    .ToLookup(entry => entry.Corporation, entry => entry.Points);

                Add(RankingType.GroupPointElysion, player, upgrades[CorporationType.ELYSION].Sum());
                Add(RankingType.GroupPointMissilis, player, upgrades[CorporationType.MISSILIS].Sum());
                Add(RankingType.GroupPointTetra, player, upgrades[CorporationType.TETRA].Sum());
                Add(RankingType.GroupPointPilgrim, player, upgrades[CorporationType.PILGRIM].Sum());

                var museumPoints = player.SoloRaidMuseumData.Values
                    .SelectMany(stage => stage.ReceivedChallengeMissions.Concat(stage.ReceivedNoLimitMissions))
                    .Distinct()
                    .Select(id => data.MuseumMissionTable.GetValueOrDefault(id))
                    .OfType<MuseumMissionRecord_Raw>()
                    .ToArray();
                Add(RankingType.MuseumTotal, player, museumPoints.Sum(mission => mission.RankingPointAmount));

                foreach (var hall in museumPoints.Where(mission => data.MuseumStageTable.ContainsKey(mission.StageId))
                             .GroupBy(mission => data.MuseumStageTable[mission.StageId].GroupId))
                    Add(RankingType.MuseumGroup, player, hall.Sum(mission => mission.RankingPointAmount), hall.Key);
            }
        }
    }

    private void Add(RankingType type, User player, int score, int hall = 0)
    {
        if (score <= 0)
            return;
        if (!boards.TryGetValue((type, hall), out var board))
            boards[(type, hall)] = board = [];
        board.Add(new Entry(player, score));
    }

    private IEnumerable<Entry> Ordered(RankingType type, int hall)
    {
        if (!boards.TryGetValue((type, hall), out var board))
            return [];

        if (type == RankingType.HardCampaign)
            return board.OrderByDescending(entry => GameData.Instance.StageDataRecords[entry.Score].ChapterId)
                .ThenByDescending(entry => GameData.Instance.StageDataRecords[entry.Score].StageChild)
                .ThenBy(entry => entry.Player.ID);

        return board.OrderByDescending(entry => entry.Score).ThenBy(entry => entry.Player.ID);
    }

    internal IEnumerable<(int ObjectiveId, int Rank)> GetRewardPlacements(User user)
    {
        foreach (var objectives in GameData.Instance.RankingTable.Values.GroupBy(objective =>
                     (objective.RankingType, Hall: objective.RankingType == RankingType.MuseumGroup ? objective.ConditionId : 0)))
        {
            var entries = Ordered(objectives.Key.RankingType, objectives.Key.Hall).Take(10).ToList();
            int index = entries.FindIndex(entry => entry.Player.ID == user.ID);
            if (index < 0)
                continue;

            foreach (var objective in objectives.Where(objective => objective.ConditionValue > 0 &&
                         entries[index].Score >= objective.ConditionValue))
                yield return (objective.Id, index + 1);
        }
    }

    public NetRankingData? GetLeader(RankingType type, int hall = 0) =>
        Ordered(type, hall).Take(1).Select(entry => ToNet(entry, 1)).FirstOrDefault();

    public (List<NetRankingData> Top, NetRankingData User) GetList(RankingType type, User player, int hall = 0)
    {
        var entries = Ordered(type, hall).ToList();
        var index = entries.FindIndex(entry => entry.Player.ID == player.ID);
        var current = index >= 0 ? ToNet(entries[index], index + 1) : ToNet(new Entry(player, 0), 0);
        return (entries.Take(100).Select((entry, i) => ToNet(entry, i + 1)).ToList(), current);
    }

    private NetRankingData ToNet(Entry entry, int rank)
    {
        var player = entry.Player;
        return new()
        {
            Rank = rank,
            Score = entry.Score,
            User = new()
            {
                Usn = (long)player.ID,
                Nickname = nicknames.GetValueOrDefault(player.ID, ""),
                GuildName = guildNames.GetValueOrDefault(player.ID, ""),
                Lv = player.userPointData.UserLevel,
                Icon = player.ProfileIconId,
                IconPrism = player.ProfileIconIsPrism,
                Frame = player.ProfileFrame,
                UserTitleId = player.TitleId,
                TeamCombat = NetUtils.GetDisplayedTeamCombat(player),
                LastActionAt = player.LastLogin.Ticks,
                Server = 1001
            }
        };
    }
}
