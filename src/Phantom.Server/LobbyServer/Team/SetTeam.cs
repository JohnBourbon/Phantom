using Phantom.Server.Database;

using Phantom.Server.Data;
using Phantom.Server.LobbyServer.Event;

namespace Phantom.Server.LobbyServer.Team;

[GameRequest("/team/setteam")]
public class SetTeam : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqSetTeam req = await ReadData<ReqSetTeam>();
        User user = GetUser();

        // TODO is this right
        ResSetTeam response = new()
        {
            Type = req.Type
        };
        response.Teams.AddRange([.. req.Teams]);

        if (req.Type == RaidRushNavigation.TeamType && RaidRushService.Presets.Any(preset => preset.Id == req.ContentsId))
        {
            lock (user)
            {
                RaidRushBattle.SaveTeams(user, req.ContentsId, req.Teams);
                JsonDb.Save();
            }
            await WriteDataAsync(response);
            return;
        }

        // Museum teams are scoped by stage. The client uses TeamType 31 and
        // sends MuseumStageTable.Id as ContentsId.
        if (req.Type == (int)TeamType.SoloRaidMuseum && req.ContentsId > 0)
        {
            lock (user)
            {
                if (!user.SoloRaidMuseumData.TryGetValue(req.ContentsId, out var museumStage))
                {
                    museumStage = new SoloRaidMuseumStageData { StageId = req.ContentsId };
                    user.SoloRaidMuseumData[req.ContentsId] = museumStage;
                }

                foreach (var newTeam in req.Teams)
                {
                    var index = museumStage.Teams.FindIndex(x => x.TeamNumber == newTeam.TeamNumber);
                    if (index >= 0)
                        museumStage.Teams[index] = newTeam.Clone();
                    else
                        museumStage.Teams.Add(newTeam.Clone());
                }

                JsonDb.Save();
            }
            await WriteDataAsync(response);
            return;
        }

        // Add team data to user data.
        // This endpoint is also called when the player merely selects another team in the lobby.
        // In that case ContentsId carries the selected team number while Teams only holds the team
        // that was edited (and is often empty). The previous implementation ignored ContentsId and
        // stored Max(TeamNumber), so the selection was silently replaced by the highest team index
        // and the lobby fell back to team 1 after every restart.
        int contentsId = user.UserTeams.TryGetValue(req.Type, out NetUserTeamData? previousTeamData)
                         && previousTeamData.LastContentsTeamNumber > 0
            ? previousTeamData.LastContentsTeamNumber
            : 1;

        if (req.ContentsId >= 1 && req.ContentsId <= 60)
            contentsId = req.ContentsId;
        else if (req.Teams.Count != 0)
            contentsId = req.Teams.Select(x => x.TeamNumber).Max();

        NetUserTeamData teamData = new() { LastContentsTeamNumber = contentsId, Type = req.Type };

        // Check for existing teams with same TeamNumber and replace or add accordingly
        foreach (var newTeam in req.Teams)
        {
            bool teamUpdated = false;
            for (int i = 0; i < teamData.Teams.Count; i++)
            {
                if (teamData.Teams[i].TeamNumber == newTeam.TeamNumber)
                {
                    // Replace existing team with same TeamNumber
                    teamData.Teams[i] = newTeam;
                    teamUpdated = true;
                    break;
                }
            }

            if (!teamUpdated)
            {
                // Add new team if TeamNumber doesn't exist
                teamData.Teams.Add(newTeam);
            }
        }

        if (!user.UserTeams.TryAdd(req.Type, teamData))
        {
            // If key already exists, we need to merge teams properly
            var existingTeamData = user.UserTeams[req.Type];
            existingTeamData.LastContentsTeamNumber = contentsId;
            existingTeamData.Type = req.Type;

            // Apply same logic to existing team data
            foreach (var newTeam in req.Teams)
            {
                bool teamUpdated = false;
                for (int i = 0; i < existingTeamData.Teams.Count; i++)
                {
                    if (existingTeamData.Teams[i].TeamNumber == newTeam.TeamNumber)
                    {
                        // Replace existing team with same TeamNumber
                        existingTeamData.Teams[i] = newTeam;
                        teamUpdated = true;
                        break;
                    }
                }

                if (!teamUpdated)
                {
                    // Add new team if TeamNumber doesn't exist
                    existingTeamData.Teams.Add(newTeam);
                }
            }
        }

        JsonDb.Save();

        await WriteDataAsync(response);
    }
}
