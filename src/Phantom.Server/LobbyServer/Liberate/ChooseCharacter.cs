using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Liberate;

[GameRequest("/liberate/choosecharacter")]
public class ChooseCharacter : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var req = await ReadData<ReqChooseLiberateCharacter>();
        var user = GetUser();
        ResChooseLiberateCharacter response;
        lock (user)
            response = Choose(user, req.CharacterId);

        await WriteDataAsync(response);
    }

    private static ResChooseLiberateCharacter Choose(User user, int id)
    {
        var data = GameData.Instance;
        ResChooseLiberateCharacter response = new() { Error = LiberateDataExpiredError.Expired };
        if (!data.LiberateCharacterTable.TryGetValue(id, out var character) ||
            !data.LiberateTypeTable.TryGetValue(character.TypeGroupId, out var type) ||
            !LiberateHelper.IsTypeOpen(user, type))
            return response;

        var steps = LiberateHelper.Steps(character);
        if (steps.Length == 0)
            return response;

        var now = DateTime.UtcNow;
        var progress = user.LiberateDatas.GetValueOrDefault(id) ??
            new NetLiberateData { CharacterId = id, Step = steps[0].MissionStep };
        if (!progress.IsCompleted)
        {
            LiberateHelper.Refresh(progress, now);
            if (progress.MissionData.Count == 0)
                return response;
        }

        if (user.CurCharacterIdId != id &&
            user.LiberateDatas.TryGetValue(user.CurCharacterIdId, out var previous) && !previous.IsCompleted)
        {
            var previousCharacter = data.LiberateCharacterTable.GetValueOrDefault(previous.CharacterId);
            var previousStep = previousCharacter is null ? null :
                LiberateHelper.Steps(previousCharacter).FirstOrDefault(x => x.MissionStep == previous.Step);
            // A reward already earned at a checkpoint remains claimable after switching.
            if (previousStep is not null && previous.ProgressPoint < previousStep.StepUpExp)
                previous.ProgressPoint = 0;
        }

        user.LiberateDatas[id] = progress;
        user.CurCharacterIdId = id;
        LiberateHelper.CompleteSocialPointMissions(progress);
        JsonDb.Save();

        response.Data = progress.Clone();
        response.Error = LiberateDataExpiredError.Success;
        return response;
    }
}
